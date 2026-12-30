"""A stand-in for xpserver on 127.0.0.1, so the wire can be tested without the XP machine.

Speaks docs/protocol.md: login, ping, run, put, get, manifest, rm, shot and errors. Files live in memory. Everything else is
replayed from server/tests/cases/*.jsonl: a case with "_answer" (recorded on the real machine) answers every request
that has all of its fields, the case with the most fields wins.

    with FakeServer(faults={"get": "corrupt"}) as srv:
        rc, out, err = srv.cli("get", r"C:\\a.txt", "a.txt")

faults maps an op, or "hello" and "login" for the two steps before it, to
  silent   say nothing more, the connection stays open (put, get, shot: in the middle of the data)
  close    drop the connection (same places)
  corrupt  flip one byte of the data (put, get, shot), so the checksum does not match

after maps an op to a function(server) that runs once behind its first answer: somebody else on the XP machine.
"""
from __future__ import annotations

import contextlib
import hashlib
import hmac
import io
import json
import os
import socket
import sys
import threading
import traceback
import zlib
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import xpctl  # noqa: E402

CASES = Path(__file__).resolve().parents[2] / "server" / "tests" / "cases"


def load_cases():
    """All cases as (request without the _ fields, recorded answer or None)."""
    lines = [ln for p in sorted(CASES.glob("*.jsonl")) for ln in p.read_text(encoding="utf-8").splitlines()]
    cases = [json.loads(ln) for ln in lines if ln.strip() and not ln.lstrip().startswith("#")]
    return [({k: v for k, v in c.items() if not k.startswith("_")}, c.get("_answer")) for c in cases]


class Drop(Exception):
    """Ends the connection."""


class FakeServer:
    def __init__(self, password="test-password", files=None, faults=None, after=None):
        self.password = password
        self.files = dict(files or {})       # Windows path -> bytes
        self.folders = {"C:\\xpctl"} | {p.rpartition("\\")[0] for p in self.files}
        self.faults = dict(faults or {})
        self.after = dict(after or {})
        self.links = []                      # junctions, full paths
        self.logins = 0
        self.requests = []                   # every request after the login
        self.cases = load_cases()
        self.stopped = threading.Event()

    def __enter__(self):
        self.listener = socket.create_server(("127.0.0.1", 0))
        self.host, self.port = self.listener.getsockname()
        threading.Thread(target=self._accept, daemon=True).start()
        return self

    def __exit__(self, *exc):
        self.stopped.set()
        self.listener.close()

    def _accept(self):
        while True:
            try:
                sock, _ = self.listener.accept()
            except OSError:
                return
            threading.Thread(target=self._serve, args=(sock,), daemon=True).start()

    def _serve(self, sock):
        with sock, contextlib.suppress(Drop, OSError, xpctl.Abort):
            self._login(sock)
            while True:
                req = xpctl.recv_json(sock)
                self.requests.append(req)
                if req["op"] == "bye":
                    return
                handler = {"put": self._put, "get": self._get, "shot": self._shot, "manifest": self._manifest,
                           "rm": self._rm}.get(req["op"])
                if handler is None:
                    self._fault(req["op"])
                answer = handler(sock, req) if handler else self._replay(req)
                self.after.pop(req["op"], lambda srv: None)(self)
                xpctl.send_json(sock, answer)

    def _fault(self, step):
        fault = self.faults.get(step)
        if fault == "silent":
            self.stopped.wait()
        if fault in ("silent", "close"):
            raise Drop

    def _mac(self, role, nonce):
        return hmac.new(self.password.encode(), f"{role}|{nonce}".encode(), hashlib.sha256).hexdigest()

    def _login(self, sock):
        self._fault("hello")
        nonce = os.urandom(16).hex()
        xpctl.send_json(sock, {"hello": "xpserver", "version": 30, "nonce": nonce})
        r = xpctl.recv_json(sock)
        self._fault("login")
        if not hmac.compare_digest(r["auth"], self._mac("client", nonce)):
            xpctl.send_json(sock, {"ok": False, "error": "auth", "code": "refused"})   # the real server waits a second first
            raise Drop
        self.logins += 1
        xpctl.send_json(sock, {"ok": True, "auth": self._mac("server", r["cnonce"])})

    def _replay(self, req):
        hits = [(c, a) for c, a in self.cases if a and all(k in req and req[k] == v for k, v in c.items())]
        if hits:
            return max(hits, key=lambda h: len(h[0]))[1]
        if any(c["op"] == req["op"] for c, _ in self.cases):
            return {"ok": False, "error": f"fakeserver: no recorded answer for {json.dumps(req)}"}
        return {"ok": False, "error": f"unbekannte op: {req['op']}", "code": "unknown_op"}

    def _put(self, sock, req):
        path = req["path"] + req["name"] if req["path"].endswith("\\") else req["path"]
        folder = path.rpartition("\\")[0]
        if folder not in self.folders and not req.get("mkdir"):
            return {"ok": False, "error": f"Zielordner fehlt: {folder}", "code": "not_found"}
        self.folders.add(folder)
        xpctl.send_json(sock, {"ok": True, "ready": True, "target": path})
        data = b""
        while len(data) < req["size"]:
            data += xpctl.recv_frame(sock)
            self._fault("put")
        data = self._damage("put", data)
        self.files[path] = data
        return {"ok": True, "size": len(data), "sha256": hashlib.sha256(data).hexdigest(), "target": path}

    def _manifest(self, sock, req):
        root = req["path"].rstrip("\\") + "\\"
        below = {p[len(root):]: d for p, d in self.files.items() if p.lower().startswith(root.lower())}
        if not below:
            known = any(c["op"] == "manifest" and c["path"] == req["path"] for c, _ in self.cases)
            return self._replay(req if known else {"op": "manifest", "path": "C:\\gibtsnicht"})    # no such folder
        only = req.get("only")
        only = None if only is None else {n.lower() for n in only}
        files = [{"name": n, "size": len(d), "mtime": "2026-12-30 20:00:00",
                  "md5": hashlib.md5(d).hexdigest() if only is None or n.lower() in only else None}
                 for n, d in sorted(below.items())]
        dirs = {"\\".join(n.split("\\")[:i]) for n in below for i in range(1, n.count("\\") + 1)}
        return {"ok": True, "exists": True, "files": files, "dirs": sorted(dirs),
                "links": [p[len(root):] for p in self.links], "errors": []}

    def _rm(self, sock, req):
        if not req.get("force"):
            return self._replay(req)
        gone = [p for p in req["paths"] if self.files.pop(p, None) is not None]
        errors = [f"{p}: gibt es nicht" for p in req["paths"] if p not in gone]
        return {"ok": not errors, "removed": gone, "error": "; ".join(errors) or None}

    def _get(self, sock, req):
        if req["path"] not in self.files:
            return {"ok": False, "error": f"keine Datei: {req['path']}", "code": "not_found"}
        data = self.files[req["path"]]
        return self._stream(sock, "get", {"ok": True, "ready": True}, data, {"size": len(data)})

    def _shot(self, sock, req):
        head = self._replay(req)
        if not head["ok"]:
            return head
        rows = bytes(i % 251 for i in range(head["stride"] * head["height"]))   # the pixels are made up
        return self._stream(sock, "shot", head, zlib.compress(rows), {})

    def _stream(self, sock, op, head, data, tail):
        xpctl.send_json(sock, {**head, "size": len(data)})
        sent = self._damage(op, data)
        for i in range(0, len(sent), xpctl.CHUNK):
            xpctl.send_frame(sock, sent[i:i + xpctl.CHUNK])
            self._fault(op)
        return {"ok": True, **tail, "sha256": hashlib.sha256(data).hexdigest()}

    def _damage(self, op, data):
        return bytes([data[0] ^ 1]) + data[1:] if self.faults.get(op) == "corrupt" else data

    def cli(self, *argv, password=None):
        """Runs xpctl.py with these arguments against this server: exit code, stdout, stderr."""
        out, err = io.StringIO(), io.StringIO()
        env = {"XPCTL_KEY": password or self.password}
        argv = ["xpctl.py", "--host", self.host, "--port", str(self.port), *argv]
        with mock.patch.dict(os.environ, env), mock.patch.object(sys, "argv", argv), \
                mock.patch.object(xpctl, "remember_host"), mock.patch.object(xpctl, "READ_TIMEOUT", None), \
                mock.patch.object(xpctl, "MACHINE", None), \
                contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            try:
                rc = xpctl.main()
            except SystemExit as e:          # argparse, or sys.exit("text"): prints the text and exits with 1
                rc = e.code if isinstance(e.code, int) else int(e.code is not None)
                if isinstance(e.code, str):
                    print(e.code, file=sys.stderr)
            except Exception:                # what a shell would show
                rc = 1
                traceback.print_exc()
        return rc, out.getvalue(), err.getvalue()

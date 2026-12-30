using System;

namespace XpServer
{
    /// <summary>Ops start and job: started programs keep their exit code and output (Core/Jobs.cs).</summary>
    public static class JobOps
    {
        [Op("start")]
        static J Start(Conn c, Req r)
        {
            return Jobs.Start(r.Need("exe"), r.Strs("args"), r.Or("cwd", null), Math.Max(0, r.Int("limit", 0)));
        }

        [Op("job")]
        static J Job(Conn c, Req r)
        {
            if (!r.Has("id")) return Jobs.List();
            string id = r.Need("id");
            if (r.Bool("kill")) Jobs.Kill(id);
            return Jobs.Show(id, (int)Math.Max(0, Math.Min(5000, r.Int("tail", 20))));
        }
    }
}

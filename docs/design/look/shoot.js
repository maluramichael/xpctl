// Takes all pictures: python3 -m http.server 8472 --bind 127.0.0.1 -d docs
// playwright-cli open about:blank && playwright-cli run-code --filename=docs/design/look/shoot.js   (from the repo root)
async page => {
  const out = {}
  await page.setViewportSize({ width: 900, height: 620 })
  for (const v of ['A', 'B', 'C'])
    for (const [s, w, h] of [['overview', 840, 560], ['overview', 640, 440], ['games', 840, 560], ['games', 640, 440], ['setup', 0, 0], ['tray', 0, 0]]) {
      await page.goto(`http://127.0.0.1:8472/design/look/mock.html?v=${v}&s=${s}&w=${w}&h=${h}`)
      const name = `${v}-${s}${w ? '-' + w : ''}`
      await page.locator('#m > div').screenshot({ path: `docs/design/look/img/${name}.png`, omitBackground: true })
      out[name] = await page.evaluate(() => document.body.dataset.rows || '-')
    }
  return out
}

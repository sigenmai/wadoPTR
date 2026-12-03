// node render.js <three.min.js> <フォルダ（mesh.json / mesh.bin / atlas.png）> <出力> [幅 高さ]
const http = require('http'), fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const [threePath, dir, outDir, w, h] = process.argv.slice(2);
const W = +(w || 1080), H = +(h || 1440);
const files = { '/render.html': path.join(__dirname, 'render.html'), '/three.min.js': threePath };
const server = http.createServer((req, res) => {
  const u = req.url.split('?')[0];
  const f = files[u] || path.join(dir, path.basename(u));
  if (!fs.existsSync(f)) { res.writeHead(404); return res.end(); }
  res.writeHead(200); fs.createReadStream(f).pipe(res);
}).listen(0, async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  const page = await browser.newPage({ viewport: { width: W, height: H } });
  page.on('console', m => { if (m.type() === 'error') console.error('page:', m.text()); });
  await page.goto(`http://localhost:${server.address().port}/render.html`);
  const n = await page.evaluate(() => window.ready);
  for (let i = 0; i < n; i++) {
    const name = await page.evaluate(i => window.renderView(i), i);
    await page.locator('canvas').screenshot({ path: path.join(outDir, name + '.png') });
    console.log(name);
  }
  await browser.close(); server.close();
});

// 拠点の確認画像を撮る：node render.js <three.min.js> <mesh フォルダ> <テクスチャのフォルダ> <出力フォルダ>
// ローカルの小さなサーバーで index.html と素材を配り、ヘッドレスの Chromium（WebGL2 / SwiftShader）で場所ごとに撮る。
const http = require('http'), fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const [threePath, meshDir, texDir, outDir] = process.argv.slice(2);
const files = {
  '/index.html': path.join(__dirname, 'index.html'), '/three.min.js': threePath,
  '/mesh.json': path.join(meshDir, 'mesh.json'), '/mesh.bin': path.join(meshDir, 'mesh.bin'),
  '/atlas.png': path.join(texDir, 'atlas.png'), '/atlas_emission.png': path.join(texDir, 'atlas_emission.png'),
};
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.bin': 'application/octet-stream' };
const server = http.createServer((req, res) => {
  const u = req.url.split('?')[0];
  const f = files[u] || (u.startsWith('/props/') && process.env.PROPS_DIR ? path.join(process.env.PROPS_DIR, path.basename(u))
    : u.startsWith('/panels/') && process.env.PANELS_DIR ? path.join(process.env.PANELS_DIR, path.basename(u)) : null);
  if (!f) { res.writeHead(404); return res.end(); }
  res.writeHead(200, { 'Content-Type': types[path.extname(f)] || 'application/octet-stream' });
  fs.createReadStream(f).pipe(res);
}).listen(0, async () => {
  const port = server.address().port;
  fs.mkdirSync(outDir, { recursive: true });
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  page.on('console', m => { if (m.type() === 'error') console.error('page:', m.text()); });
  await page.goto(`http://localhost:${port}/index.html`);
  const n = await page.evaluate(() => window.ready);
  const only = process.env.ONLY ? process.env.ONLY.split(',') : null;
  for (let i = 0; i < n; i++) {
    const name = await page.evaluate(i => window.meta.locations[i].name, i);
    if (only && !only.some(o => name.startsWith(o))) continue;
    const t0 = Date.now();
    await page.evaluate(i => window.renderLocation(i), i);
    await page.locator('canvas').screenshot({ path: path.join(outDir, name + '.png') });
    console.log(name, (Date.now() - t0) + 'ms');
  }
  await browser.close(); server.close();
});

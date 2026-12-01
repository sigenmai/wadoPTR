const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const p = await b.newPage({ viewport:{width:1280,height:720} });
 await p.goto('file://' + __dirname + '/bag.html'); await p.evaluate(a => window.render(a), require('./hud_atlas.json'));
 await p.waitForTimeout(500); await p.screenshot({ path: __dirname + '/bag.png' }); await b.close(); })();

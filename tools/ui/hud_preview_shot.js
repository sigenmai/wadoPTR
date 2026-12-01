const { chromium } = require('playwright');
const base = { Slot0Icon:'item_4', Slot1Icon:'item_7', Slot2Icon:'item_12', PickIcon:'pick_2' };
const scenes = {
 a: { bg:'bg_shaft.png', mine:true, hp:0.87, sprite:{...base, Feed0Icon:'ore_8', Feed1Icon:'ore_8', Feed2Icon:'ore_6'}, scaleX:{DigFill:0.6, BagFill:0.58}, hide:['Banner','Feed3'],
      text:{TimerText:'8:24', MessageText:'掘れ！ 時間内に帰りのトロッコへ\n[#ffd24a]古い坑道の宝箱が多い', LabelText:'鉄', Count0:'', Count1:'', Count2:'2', KeyHint:'Q 選ぶ / F 使う', BagText:'7/12', MoneyText:'1250', Feed0Text:'+1 鉄', Feed1Text:'+1 鉄', Feed2Text:'+1 石炭'}, cap:'鉱山の中' },
 b: { bg:'bg_vault.png', mine:true, hp:1.0, sprite:{...base, Slot0Icon:'item_3', Slot1Icon:'item_10', Slot2Icon:'item_8', PickIcon:'pick_5', Feed0Icon:'gem', Feed1Icon:'ore_11', Feed2Icon:'coin'}, scaleX:{DigFill:0, BagFill:0.55}, hide:['Banner','Dig','Feed3'],
      text:{TimerText:'5:02', MessageText:'宝箱：186 G・金 ×2\n[#ffd24a]遺物：苔むした歯車！', Count0:'4', Count1:'', Count2:'3', KeyHint:'Q 選ぶ / F 使う', BagText:'11/20', MoneyText:'1436', Feed0Text:'苔むした歯車', Feed1Text:'+2 金', Feed2Text:'+186 G'}, cap:'宝箱' },
 c: { bg:'bg_temple.png', mine:true, hp:0.22, flash:true, sprite:{...base, Slot0Icon:'item_13', Slot1Icon:'item_4', Slot2Icon:'item_9', PickIcon:'pick_6'}, scaleX:{DigFill:0, BagFill:0.9}, hide:['Banner','Dig','Feed0','Feed1','Feed2','Feed3'],
      text:{TimerText:'0:48', MessageText:'[#d070ff]ハンターに気づかれた！\n走って逃げろ', Count0:'', Count1:'', Count2:'', KeyHint:'Q 選ぶ / F 使う', BagText:'18/20', MoneyText:'3120'}, color:{TimerText:'#ff4a3a'}, cap:'ハンター（体力が少ないと玉が脈打つ・ダメージで赤く光る）' },
 d: { bg:'bg_workshop.png', mine:false, hp:1, sprite:{...base, PickIcon:'pick_2', Feed0Icon:'coin'}, scaleX:{BagFill:0}, hide:['Ribbon','Timer','Feed1','Feed2','Feed3'],
      text:{TitleText:'鉄のツルハシ', BagText:'0/12', MoneyText:'1250', Feed0Text:'-300 G'}, color:{TitleText:'#ffd84d'}, cap:'拠点：強化（垂れ幕が落ちてくる）' },
};
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1280, height: 720 } });
  for (const [k, sc] of Object.entries(scenes)) { await p.goto('file://' + __dirname + '/hud2.html'); await p.evaluate(a => { window.ATLAS = a; }, require('./hud_atlas.json')); await p.evaluate(s => window.render(s), sc); await p.screenshot({ path: __dirname + '/hud2_' + k + '.png' }); }
  await b.close();
})();

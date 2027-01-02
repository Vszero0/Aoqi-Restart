// BufferConsts.BUFF_ATTR_CHANGE indices, independent of the Core Stat enum.
const stats=['物攻','魔攻','超攻','攻','命中','暴击','破击','伤害','物防','魔防','超防','防','闪避','格挡','防暴','减伤','受伤加深','全属性','超物攻','超魔攻','超物防','超魔防'];
const words={strong_grass:'神强效 · 神草',strong_water:'神强效 · 神水',strong_fire:'神强效 · 神火',strong_dark:'神强效 · 神暗',strong_light:'神强效 · 神光',
 crit:'暴击',block:'格挡',miss:'闪避',counter:'反击',weak:'弱效',strong:'强效',immune:'免疫',freeze:'冰冻',burn:'烧伤',poison:'中毒',stun:'眩晕',sleep:'睡眠',hero:'英雄',passive:'被动',undying:'不死',dispel:'驱散'};
const common={full_anger:'满气势',full_anger_gold:'满气势 · 金焰',block_shield:'格挡护罩',death_wing:'阵亡光翼',
 unique_charge_normal:'超杀蓄力',unique_charge_black:'黑屏蓄力'};
const layers={
 adjust:['可调 · 战斗反馈',{}],
 L0:['L0 · 战场与布阵',{map:'界面位置总览',grid:'双方九宫格',ring:'选中光圈',arena:'战场底图'}],
 L1:['L1 · 遮罩和镜头',{dim:'超杀压暗',shake:'受击震屏',red:'暴击红边'}],
 L2:['L2 · 精灵与常驻状态',{'action:idle':'待机','action:hurt':'受击','action:normal':'普通技','action:super':'超杀技',
 move:'近战移位',blink:'闪避后撤',bars:'生命、灵盾、气势',...Object.fromEntries(Object.keys(BATTLE.common).filter(k=>k.startsWith('status_')||k.startsWith('full_')||k==='death_wing').map(k=>[k,common[k]||words[k.slice(7)]||k]))}],
 L3:['L3 · 技能与命中',{'fx:normal':'普攻特效','fx:super':'超杀特效',unique_charge_normal:'常规蓄力',unique_charge_black:'黑屏蓄力',block_shield:'格挡护罩',bolt:'远程弹道'}],
 L4:['L4 · 战斗提示',{title:'超杀技名',heal:'治疗',shield:'灵盾变化',reflect:'反弹',revive:'复活',...Object.fromEntries(Object.keys(BATTLE.sprites).filter(k=>k.startsWith('callout_')).map(k=>[k,words[k.slice(8)]||k]))}],
 L5:['L5 · 全屏演出',{own:'当前精灵超杀播片或动作层',...Object.fromEntries(Object.keys(BATTLE.movies).map(k=>[k,BATTLE.units.find(u=>u.visual.superMovie===k)?.name||k]))}],
 L6:['L6 · 界面与信息',{queue:'回合与出手顺序',hero:'英雄技横幅',log:'战报展开',controls:'战斗中 · 暂停、倍速、跳过',pausedControls:'暂停后 · 声音和返回',tip:'精灵悬停信息',trial:'试用标记',debug:'调试与回放'}],
 end:['战斗前后 · 页面区域',{loading:'经典加载',style11:'加载样式 11',exp:'经验与奖励',win:'胜利',lose:'失败',report:'试用报告'}]
};
const sceneKey=()=>$('scene').value;
const selectedUnit=()=>BATTLE.units.find(u=>u.id===+$('unit').value);
const frameAt=(clip,t)=>clip.frames[Math.floor(t*clip.fps/1000)%clip.frames.length];
let tourElapsed=0,tourLast=0;
function advanceScene(){
  const s=$('scene'),l=$('layer');
  if(s.selectedIndex+1<s.length)s.selectedIndex++;
  else{l.selectedIndex=(l.selectedIndex+1)%l.length;showOptions();}
  choose();currentTime=0;play();
}
function initLibrary(){
  $('tour').onchange=()=>{tourElapsed=0;tourLast=performance.now();if($('tour').checked)play();else pause();};
  layers.adjust[1]=Object.fromEntries(Object.entries(fields).map(([k,v])=>[k,v[0]]));
  stats.forEach((label,i)=>$('stat').add(new Option(label,i,false,i===8)));
  for(const [k,[title]] of Object.entries(layers))$('layer').add(new Option(title,k));
  $('layer').onchange=()=>{showOptions();choose();};
  $('scene').onchange=choose;
  for(const [key,step] of [['prev',-1],['next',1]])$(key).onclick=()=>{
    const s=$('scene');s.selectedIndex=(s.selectedIndex+step+s.length)%s.length;choose();
  };
}
function showOptions(key){
  const options=layers[$('layer').value][1];$('scene').replaceChildren();
  for(const [id,label] of Object.entries(options))$('scene').add(new Option(label,id,false,id===key));
  updateProgress();
}
function updateProgress(){
  $('progress').textContent=($('scene').selectedIndex+1)+' / '+$('scene').length;
}
function choose(){
  updateProgress();selectMode($('layer').value==='adjust'?sceneKey():'browse');
}
function sceneClip(u,k){
  if(k.startsWith('action:'))return k==='action:idle' && $('row').value==='3' && u.boss?u.boss:u.actions[k.slice(7)];
  if(k.startsWith('fx:'))return u.effects[k.slice(3)];
  if($('layer').value==='L5')return BATTLE.movies[k==='own'?(u.visual.superMovie||u.visual.superTimeline?.front||u.visual.superTimeline?.back):k];
  return k==='block_shield'?null:BATTLE.common[k];
}
function sceneDuration(){
  const k=sceneKey(),clip=sceneClip(selectedUnit(),k);
  if(k==='block_shield'||k.startsWith('callout_'))return 1160;
  return clip?Math.round(1000*clip.frames.length/clip.fps):k==='red'?1200:k==='shake'?600:k==='title'?1160:1200;
}
function showDesign(){
  const u=selectedUnit(),k=sceneKey(),group=$('layer').value,clip=sceneClip(u,k),action=k.startsWith('action:');
  const descriptions={
    L0:'战场逻辑尺寸 960 × 540。双方各九个落脚点，前中后列和上中下排可独立切换。独阵 BOSS 只改显示站位。',
    L1:k==='shake'?'演示非暴击震屏。40 ms 时背景和战场一起下移 15 px，80 ms 归位，120 ms 解锁。预览每 600 ms 重播一次。':'遮罩位于场景和精灵之间。震屏带动战场，回合栏与操作区保持固定。红边覆盖屏幕。',
    L2:'精灵以脚底为基准。控制特效在身体约 80% 高处，持续伤害在 42% 高处。头顶状态条在飘字期间暂时隐藏。',
    L3:'选择命中目标查看特效。实际播放还受攻击方向、技能时间轴和多目标数量影响。',
    L4:'暴击位于前上角，免疫在身体中心，格挡和闪避在身前，反击和反弹在身后，强弱提示在脚底。单跳跟随目标顶边，连击板独立显示。',
    L5:'单独预览一个图层。专属播片按指令插入，序章前景和背景随动作播放。默认优先预览播片，其次为超杀前景、背景。',
    L6:'出手队列位于正上方，战报在底部中央，控制区在右下角，暂停后向左展开声音和返回。悬停卡跟随指针避开屏幕边缘。',
    end:'独立页面覆盖战场。试用仅展示统计，提供回放、重试和切换场景，不结算奖励。'
  };
  const note={block_shield:'15 帧护罩，25 fps 循环。和格挡字一起淡入、停留、淡出。',move:'接近目标后回到原落脚点。实际距离取决于双方体型。',blink:'未命中时向后滑动并回位。',death_wing:'阵亡时精灵淡出，光翼在头顶条位置播放。',title:'超杀技名在头顶显示，最长约 1.16 秒。',heal:'治疗数字位于头顶。',shield:'灵盾数字位于头顶。破盾时盾伤累计在生命伤害上方。',debug:'开发入口受场景和运行模式控制，具体面板跟随 Unity 调试界面。'};
  note.red='单层示例。红边显示 1 帧（40 ms），直接消失。实战中暴击和各目标连击能同时叠加。预览间隔 1.2 秒。';
  const missing=!clip&&(group==='L5'||k.startsWith('fx:')) || k==='title'&&!u.title;
  const diagram=['map','move','blink','bolt','shake','dim','reflect','revive'].includes(k)||['L6','end'].includes(group);
  const status=missing?'当前精灵没有对应素材':diagram?'区域示意 · 只读':clip?clip.frames.length+' 帧 · '+clip.fps+' fps · 只读':'图层预览 · 只读';
  const el=$('design');el.replaceChildren();
  const add=(tag,text)=>{const n=document.createElement(tag);n.textContent=text;el.append(n);return n;};
  add('b',status);
  add('p',note[k]||descriptions[group]);
  if(action&&clip){
    const ref=clip.height||u.visual.motionHeights?.[k.slice(7)]||clip.refHeight;
    add('p','动作身体参考高 '+ref+' px · 首帧可见高 '+(clip.height||clip.refHeight)+' px。虚线标出待机基准和脚底。');
  }
  if(k.startsWith('fx:')){
    const key=k.slice(3);
    if(u.visual[key+'Geometry']){
      const [dx,dy,w,h]=u.visual[key+'Geometry'].effect;
      add('p','原片裁切范围 '+w+' × '+h+' px，中心相对注册点 ('+dx+', '+dy+')。预览以所选精灵为受击方。');
    }
    add('p','配置命中段数 '+(u.visual[key+'Hits']?.length||1)+' · '+(u.visual[key+'Pos']===10?'目标原点':'身体中心'));
  }
  for(const [key,title] of Object.entries(layers[group][1])){
    const b=add('button',title);if(k===key)b.className='active';
    b.onclick=()=>{$('scene').value=key;choose();};
  }
  $('caption').textContent=missing?'暂无对应素材，可切换精灵或选择其他项目。':'分层演示只播放所选项目。实际技能的联动、遮挡与时序以 Unity 回放为准。';
  currentTime=k==='red'?0:k==='shake'?40:Math.min(320,sceneDuration()*.35);
}
function textAt(s,x,y,size=15,color='#fff'){
  ctx.save();ctx.font='bold '+size+'px "Microsoft YaHei"';ctx.textAlign='center';ctx.textBaseline='middle';
  ctx.lineWidth=3;ctx.strokeStyle='#17253f';ctx.strokeText(s,x,y);ctx.fillStyle=color;ctx.fillText(s,x,y);ctx.restore();
}
function region(label,x,y,w,h){
  ctx.save();ctx.fillStyle='#101e38b0';ctx.fillRect(x-w/2,y-h/2,w,h);
  ctx.strokeStyle='#ffe392';ctx.setLineDash([6,4]);ctx.strokeRect(x-w/2,y-h/2,w,h);
  textAt(label,x,y);ctx.restore();
}
function drawHud(u,other){
  sprite('round_res_bg',480,24,.5);
  for(const [i,pet] of [u,other].entries()){
    if(!pet?.avatar)continue;
    const pic=image(pet.avatar),x=480+(i?1:-1)*88*-$('side').value;
    if(pic.naturalWidth){ctx.save();ctx.beginPath();ctx.arc(x,17,14,0,Math.PI*2);ctx.clip();ctx.drawImage(pic,x-14,3,28,28);ctx.restore();}
  }
  for(const [i,x] of [430,480,530].entries())textAt(i===1?'1':'0',x,17,14,'#ffe69c');
  const k=mode==='browse'?sceneKey():'';
  if(k!=='log'){sprite('top_plaque',480,530,82/210,20/60);textAt('战报',480,530,11,'#ffdc7a');}
  drawControls(k==='pausedControls');
}
function drawControls(paused){
  const button=(key,x)=>sprite('btn_'+key,x,510,38/78);
  if(paused){button('back',742);button('audio_on',786);}
  button(paused?'play':'pause',840);button('speed_1x',884);button('skip',928);
}
function drawScene(u,a,f,t){
  const k=sceneKey(),layer=$('layer').value,clip=sceneClip(u,k),v=u.visual;
  const {x,y,h,center,hit,head}=a;
  const p=t/sceneDuration(),ratio=clamp(h/155,.52,1.85);
  const effect=(cx,cy,size,dir=1)=>{
    const s=size/Math.max(...clip.sourceSize);
    blit(image(clip.image),frameAt(clip,t),cx,cy,s*dir,s);
  };
  if(k==='map'){
    region('回合与出手队列',480,64,255,28);
    region('英雄技横幅',480,112,370,46);
    region('头顶条 / 技名',clamp(x,100,860),head,180,28);
    region('增减益 / 状态',x,center,124,30);
    region('强效 / 弱效',x,y+14,114,26);
    region('连击汇总',clamp(a.midX+f*config.comboX,200,960),clamp(a.top-config.comboY,175,540)-50,280,100);
    region('伤害 / 治疗',a.midX+f*config.digitX,a.top-config.digitY-15,118,30);
    region('战报',480,492,360,50);
    region('控制区',884,510,126,38);
  }
  if(k==='grid')for(const team of grid)for(const row of team)for(const [gx,gy] of row)sprite('target_ring',gx,gy*540/560,.56,.34);
  if(k==='ring')sprite('target_ring',x,y,.74,.64);
  if(k.startsWith('action:') && $('guides').checked){
    ctx.save();ctx.setLineDash([5,3]);ctx.strokeStyle='white';ctx.shadowBlur=4;ctx.shadowColor='black';
    for(const yy of [y,y-h]){ctx.beginPath();ctx.moveTo(x-100,yy);ctx.lineTo(x+100,yy);ctx.stroke();}
    ctx.restore();
  }
  if(k==='bars')sprite('flash_shield',x-39,head-14.8,.4,.46);
  if(clip && k.startsWith('status_')){
    const control=['status_freeze','status_stun','status_sleep'].includes(k);
    effect(x,y-h*(control?.8:.42),ratio*(control?85:105));
  }
  if(clip && k.startsWith('full_'))effect(x,y-70*ratio,180*ratio);
  if(clip && k==='death_wing')effect(x,head,115);
  if(clip && k.startsWith('unique_'))effect(x,center,k.endsWith('black')?280:230);
  if(k==='block_shield'||k==='callout_block')shieldMovie(a,t);
  if(clip && k.startsWith('fx:')){
    const key=k.slice(3),geo=v[key+'Geometry'];
    if(geo){
      const [dx,dy,w,h]=geo.effect, [rx,ry,ref]=geo.idle, ratio=a.h/ref;
      const ox=x+f*rx*ratio, oy=y+ry*ratio;
      const b=geo.bounds, atOrigin=v[key+'Pos']===10;
      const cx=b?ox-(b[0]+b[2])*ratio/2:ox-f*(a.midX-ox);
      const cy=b?oy+(b[1]+b[3])*ratio/2:a.midY;
      const px=atOrigin?ox:cx, py=atOrigin?oy:cy;
      blit(image(clip.image),frameAt(clip,t),px-f*dx,py+dy,-f*w/clip.sourceSize[0],h/clip.sourceSize[1]);
    }else{
      const size=key==='super'?272:164;
      const ground=y-.4*size*clip.sourceSize[1]/Math.max(...clip.sourceSize);
      effect(x,v[key+'Pos']===10?ground:center,size,-f);
    }
  }
  if(k==='bolt')region('弹道',960-x+(2*x-960)*p,center,66,26);
  if(layer==='L5'&&clip){
    const s=Math.min(960/clip.sourceSize[0],540/clip.sourceSize[1]);
    blit(image(clip.image),frameAt(clip,t),480,270,s);
  }
  if(k==='title'&&u.title){
    const img=image(u.title);
    if(img.naturalWidth){const s=Math.min(240/img.width,60/img.height);ctx.drawImage(img,a.midX-img.width*s/2,a.top-img.height*s/2,img.width*s,img.height*s);}
  }
  if(k.startsWith('callout_')){
    const word=k.slice(8),feet=[x+f*config.elementX,y-config.elementY,config.elementScale/100];
    const front=[a.front,a.midY,1];
    const anchor=({crit:[a.front,a.top,1],miss:front,block:front,counter:[a.back,a.midY,1],
      immune:[a.midX,a.midY,1],weak:feet,strong:feet})[word]||(word.startsWith('strong_')?feet:null);
    if(anchor)verdict(k,...anchor,t);
    else {
      ctx.save();ctx.globalAlpha=clamp((1-t/860)/.28,0,1);sprite(k,x-114*f,hit-62,.5);ctx.restore();
    }
  }
  if(k==='reflect'||k==='revive')textAt(k==='reflect'?'反弹':'复活',x-78*f,hit+(k==='reflect'?62:-62),24,'#ffcf62');
  if(k==='heal'||k==='shield'){
    const shield=k==='shield',prefix=shield?'num_shield_':'num_green_';
    const seq=(shield?['head','minus']:['plus']).concat(['1','2','8','0']).map(n=>prefix+n);
    digits(seq,a.midX+f*config.digitX,a.top-config.digitY,config.digitScale/100,t);
  }
  if(k==='hero'){sprite('panel_card_bg',480,112,370/256,46/160);sprite('icon_hero',321,112,.6);sprite('callout_hero',364,112,.6);textAt('英雄技名称与效果',524,112);}
  if(k==='queue')region('当前出手',422,67,100,32);
  if((k==='controls'||k==='pausedControls')&&!$('hud').checked)drawControls(k==='pausedControls');
  if(k==='tip')region('悬停 · 属性与状态详情',clamp(x+f*160,142,818),clamp(center,135,400),284,224);
  if(k==='trial')textAt('试用',x,head-30,13,'#ffdf79');
  if(k==='log'){sprite('flash_log_box',480,497,360/223,82/75);textAt('战报 · 伤害 / 治疗 / 状态',480,497);}
  if(k==='debug')region('调试工具 · 依运行模式开放',480,270,360,80);
  if(layer==='end'){
    ctx.fillStyle='#060e22ab';ctx.fillRect(0,0,960,540);
    function tile(path,x,y,w,h){
      const img=image(path);if(img.naturalWidth)ctx.drawImage(img,x-w/2,y-h/2,w,h);
    }
    if(k==='loading'||k==='style11'){
      const dir=BATTLE.hud.replace('battle/hud_atlas.png','loading/battle/')+(k==='loading'?'classic_default/':'style_11/');
      tile(dir+(k==='loading'?'bg_arena_official.jpg':'bg_style_11.jpg'),480,270,960,540);
      if(k==='loading'){
        tile(dir+'star_rune_official.png',480,245,340,340);
        tile(dir+'vs_letter_v.png',446,245,100,122);tile(dir+'vs_letter_s.png',520,245,100,122);
        region('我方头像',230,250,146,146);region('敌方头像',730,250,146,146);
      }
      tile(dir+'battle_bar_frame.png',480,465,570,26);textAt('加载进度 · 提示',480,492);
    }else if(k==='exp'){
      const dir=BATTLE.hud.replace('hud_atlas.png','settlement/gainexp_');
      tile(dir+'panel_bg.png',480,270,762,454);
      for(let i=0;i<6;i++)tile(dir+'card_'+(i?'empty':'filled')+'.png',480+(i-2.5)*117,209,112,166);
      tile(dir+'title.png',480,73,206,48);
      region('道具与奖励',480,362,570,82);
    }else if(k==='report'){
      region('试用精灵 · 贡献与战斗统计',480,338,460,112);
      region('再试一次',395,433,154,46);region('返回',565,433,154,46);region('回放本局',480,478,104,30);
    }else{
      const win=k==='win';
      for(const [suffix,cy,w,h] of [['ribbon',win?199:186,780,win?148:154],['emblem',win?149:143,win?324:336,win?272:190],[win?'btn_great':'btn_ok',348,150,54]]){
        const sp=BATTLE.result[k+'_'+suffix];if(sp)blit(image(BATTLE.resultImage),sp,480,cy,w/sp.rect[2],h/sp.rect[3]);
      }
    }
  }
}

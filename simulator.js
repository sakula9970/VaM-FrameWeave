// FrameWeave website demo. All settings and illustrative readings stay in this tab.
(() => {
  'use strict'
  const $ = id => document.getElementById(id)
  const root = $('sim'), host = $('simHost'), dialog = $('simDialog')
  const pages = ['控制中心','超分辨率','帧生成','神经渲染','画面增强','呈现优化','性能监控','系统设置']
  const tour = [
    ['控制中心',0,'打开帧生成，选 3×，再点「应用并保存」。模拟重启后，看看示例输出帧率怎么变。'],
    ['超分辨率',1,'切换渲染引擎，再打开画质档位。DLSS 的原生细节保留全分辨率，并暂停抖动和锐化。'],
    ['帧生成',2,'选 XeSS → 增强，试试 6× 或自动倍率。启动时未开插帧，应用后可在这里模拟重启。'],
    ['新版 NR',3,'选择推荐预设，拖动滑块微调。打开窄侧栏，按住「看原图」对比示例图。'],
    ['旧版 NR',3,'试试标准、自然和电影三种风格，或单独调节人物分区。游戏中需要自行导入旧版组件。'],
    ['性能监控',6,'这里显示游戏的基础帧率，回到控制中心可看插帧后的输出。演示按 60 基础 FPS 举例。'],
    ['窄侧栏',3,'拖动滑杆，按住「看原图」比较变化。样图只演示整体混合和色调，不模拟模型推理和局部分区。'],
    ['VR 设置',7,'打开「旧版 NR · VR」，再切到旧版 NR 的「性能与模型」。两处开关联动，桌面 NR 保持原状态。']
  ]
  const notes = {4:'关闭超分后，也可以让 RCAS 单独运行。原生细节模式会暂停锐化。',5:'试试桌面窗口的呈现模式。网页不会改变你的窗口状态。',7:'VR 开关会独立保存。需要 DX11、RTX 30 / 40 / 50 和本地导入的旧版组件。桌面超分、插帧和锐化在 VR 中暂停。'}
  const icons = {
    0:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
    1:'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6M8 16l9-9m-6 0h6v6',
    2:'M2 7l10-5 10 5-10 5zM2 12l10 5 10-5M2 17l10 5 10-5',
    3:'M10 3l2.2 7L19 12l-6.8 2L10 21l-2-7-6-2 6-2zM19 2v6m-3-3h6',
    4:'M2 4h20v16H2zM2 17l6-7 5 5 4-4 5 5M16 8h.5',
    5:'M2 3h20v14H2zM7 21h10m-5-4v4M6 12l4-4 4 3 4-5',
    6:'M1 12h5l4-9 5 18 3-9h5',7:'M3 5h2m4 0h12M3 12h11m4 0h3M3 19h5m4 0h9M5 3h4v4H5zM14 10h4v4h-4zM8 17h4v4H8z',
    close:'M5 5l14 14M19 5L5 19', zoom:'M15 15l6 6M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0M10 7v6m-3-3h6',
    fit:'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6',
    help:'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M9 9a3 3 0 1 1 5 2c-1 1-2 1-2 3m0 3h.01',
    right:'M9 5l7 7-7 7', chip:'M5 5h14v14H5zM9 9h6v6H9zM9 2v3m6 0V2M9 19v3m6 0v-3M2 9h3m0 6H2m17-6h3m0 6h-3',
    clock:'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M12 6v6l4 3',
    undo:'M9 5l-5 5 5 5M4 10h11a5 5 0 1 1 0 10H8',
    check:'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M7 12l3 3 7-7',
    eye:'M1 12q11-16 22 0Q12 28 1 12M15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0',
    slim:'M2 4h20v16H2zM15 4v16M6 9l3 3-3 3'
  }
  const svg = key => `<svg aria-hidden="true" viewBox="0 0 24 24"><path d="${icons[key]}"/></svg>`
  const engines = ['DLSS','FSR','XeSS'], styles = ['标准','自然','电影']
  const ratings = ['超级性能','性能','均衡','质量','超高质量','DLAA','原生细节']
  const regions = ['场景','头部与头发','躯干','四肢','私密部位','服装']
  const fields = ['style','amount','tone','structure','skin','blend','color','skinDetail','skinColor','envDetail','envColor']
  const looks = {
    写实:['自然',65,85,90,55,85,65,70,60,95,85],
    动漫:['标准',40,55,30,10,70,85,20,65,65,95],
    电影:['电影',80,110,75,40,90,80,60,65,100,95],
    仿旧版:['标准',100,100,100,-1,60,100,100,100,100,100]
  }
  const matchesLook=name=>fields.every((f,i)=>d[f]===looks[name][i])
  const defaults = {
    sr:true,srEngine:'DLSS',quality:'原生细节',model:'自动',fsr:'FSR 3.1',
    fg:false,fgEngine:'DLSS',rate:'2×',preset:'B · 画质优先',xe:'原版',goal:'120',ui:false,
    pace:false,target:'跟随屏幕刷新率',custom:135,
    nr:false,adapter:'NVIDIA',style:'标准',order:'超分后',amount:60,tone:100,structure:100,skin:-1,
    blend:100,color:100,skinDetail:100,skinColor:100,envDetail:100,envColor:100,
    scale:50,passes:'1 次',nrModel:'INT8 原版',transfer:'残差匹配',
    oldStyle:'标准',oldOrder:'超分前',oldBlend:100,oldTone:100,oldStructure:100,oldPasses:'1 次',mask:false,soft:12,
    rcas:false,sharp:30,standalone:false,jitter:true,exposure:true,
    flip:'自动',fit:true,detect:true,release:true,resume:true,motion:true,legacyVr:false,camera:'自动跟随'
  }
  regions.forEach((_,i)=>Object.assign(defaults,{['mix'+i]:100,['tone'+i]:100,['detail'+i]:100}))
  // Separate the editing buffer, the saved configuration and the route loaded on startup.
  let d={...defaults}, saved={...d}, boot={...d}, running={...d}, slots=[], page=0, tab=0, region=1
  let slim=false, closed=false, monitor=true, message='', popup='', comparing=false
  const old=()=>d.adapter==='旧版 NR'
  const sr=s=>s.srEngine==='自动'?'DLSS':s.srEngine
  const fg=s=>s.fgEngine==='自动'?'DLSS':s.fgEngine
  const enhanced=s=>fg(s)==='XeSS' && s.xe==='增强 · 实验'
  const auto=s=>enhanced(s) && s.rate==='自动 · 2–4×'
  const target=s=>s.target==='自定义'?s.custom:s.target==='跟随屏幕刷新率'?160:Number(s.target)
  const native=()=>d.sr && d.quality==='原生细节'
  const changed=()=>Object.keys(d).filter(k=>d[k]!==saved[k])
  const fgLive=s=>boot.fg && fg(boot)!=='FSR' && fg(s)===fg(boot) && enhanced(s)===enhanced(boot)
  function pending(s){
    const items=[]
    if(sr(s)!==sr(boot) || (sr(s)==='FSR' && s.fsr!==boot.fsr))items.push('渲染引擎')
    if(fg(s)!==fg(boot))items.push('插帧引擎')
    else if(enhanced(s)!==enhanced(boot))items.push('XeSS 后端')
    else if(fg(s)==='DLSS' && s.preset!==boot.preset)items.push('帧生成预设')
    if(s.fg!==boot.fg && !fgLive(s) && fg(s)===fg(boot))items.push(s.fg?'加载帧生成':'关闭帧生成')
    if((s.nr && s.adapter==='AMD · 实验')!==(boot.nr && boot.adapter==='AMD · 实验'))items.push('NR 适配器')
    if(s.nr && s.adapter==='NVIDIA' && (s.order!==boot.order || s.transfer!==boot.transfer))items.push('NR 处理方式')
    return items
  }
  function pace(s){
    // Illustrate a constant 60 FPS scene. Do not predict any GPU's real performance.
    const rate=!s.fg?1:auto(s)?Math.min(4,Math.max(2,Math.round(+s.goal/60))):parseInt(s.rate)
    const cap=s.fg && s.pace && !auto(s)?Math.floor(target(s)/rate):0
    const base=Math.min(60,cap||60)
    return {rate,cap,base,output:base*rate}
  }
  const titles={adapter:'NR 适配器',nr:'神经渲染',custom:'自定义目标帧率',oldStyle:'旧版基础风格',oldOrder:'旧版处理顺序',style:'基础风格',amount:'整体强度',tone:'局部色调',structure:'局部结构',skin:'皮肤结构',blend:'画面混合',color:'颜色混合',skinDetail:'皮肤细节',skinColor:'皮肤颜色',envDetail:'环境细节',envColor:'环境颜色'}
  const action=(key,text,cls='',label='')=>`<button type="button" class="${cls}" data-act="${key}" ${label?'aria-label="'+label+'" title="'+label+'"':''}>${text}</button>`
  const chip=(text,hot=false)=>`<small class="chip ${hot?'hot':text==='需重启'?'restart':''}">${text}</small>`
  const toggle=(k,label)=>`<button type="button" role="switch" aria-label="${label}" aria-checked="${d[k]}" data-toggle="${k}" class="switch"><i></i></button>`
  function strip(k,label,items,val=d[k]){
    return `<div class="seg" role="group" aria-label="${label}">${items.map(v=>`<button data-key="${k}" data-v="${v}" aria-pressed="${val===v}">${v}</button>`).join('')}</div>`
  }
  function select(k,label,items,val=d[k],disabled=[]){
    return `<select aria-label="${label}" data-select="${k}">${items.map(v=>`<option ${disabled.includes(v)?'disabled':''} ${v===val?'selected':''}>${v}</option>`).join('')}</select>`
  }
  const row=(title,control,help='',tag='')=>`<div class="setting"><div><strong>${title}</strong> ${tag?chip(tag,tag.startsWith('实时')):''}${help?`<small>${help}</small>`:''}</div><div class="param">${control}</div></div>`
  const box=content=>`<div class="pane">${content}</div>`
  const tip=text=>`<div class="hint">${svg('help')}<span>${text}</span></div>`
  function range(k,title,max=100,min=0,unit='%'){
    return `<div class="slider"><label for="r-${k}">${title}</label><input id="r-${k}" type="range" min="${min}" max="${max}" value="${d[k]}" data-range="${k}" style="--fill:${(d[k]-min)*100/(max-min)}%"><div class="readout${k==='skin'&&d[k]===-1?' follow':''}"><input type="number" aria-label="${title}数值" min="${min}" max="${max}" data-num="${k}" value="${d[k]}"><span>${unit}</span></div></div>`
  }
  const group=(label,input)=>`<div class="field"><small>${label}</small>${input}</div>`
  const engine=(k,detail=false)=>strip(k,k==='srEngine'?'渲染引擎':'插帧引擎',detail?['自动',...engines]:engines,detail?d[k]:k==='srEngine'?sr(d):fg(d))
  const quality=()=>select('quality','画质档位',sr(d)==='DLSS'?ratings:[...ratings.slice(0,5),'原生 AA'])
  const model=()=>sr(d)==='FSR'?select('fsr','FSR 版本',['FSR 3.1','FSR 4 · 实验'],d.fsr,['FSR 4 · 实验']):sr(d)==='DLSS'?strip('model','模型预设',['自动','K','L','M']):'由 XeSS 管理'
  const rate=()=>fg(d)==='FSR'?'固定 2×':enhanced(d)?select('rate','生成倍率',['2×','3×','4×','5×','6×','自动 · 2–4×']):strip('rate','生成倍率',['2×','3×','4×'])
  const fgKey=()=>fg(d)==='XeSS'?'XeSS 后端':'模型预设'
  function preset(detail=false){
    if(fg(d)==='XeSS')return select('xe','XeSS 后端',['原版','增强 · 实验'])
    if(fg(d)==='FSR')return '由引擎管理'
    return (detail?strip:select)('preset','帧生成预设',['A · 标准','B · 画质优先','C · 性能优先'])
  }
  const order=()=>d.adapter==='AMD · 实验'?'由适配器管理':strip(old()?'oldOrder':'order','处理顺序',['超分前','超分后'])
  const look=()=>strip(old()?'oldStyle':'style','基础风格',styles)
  const adapters=['旧版 NR','NVIDIA','AMD · 实验']
  function moduleRow(n,k,sub,content){
    const title=pages[n]
    return `<div class="module ${d[k]?'active':''}">${action('page'+n,`<i>${svg(n)}</i><span><b>${title}${svg('right')}</b><small>${d[k]?sub:'已关闭'}</small></span>`,'moduleName',title+'详细设置')}${content}${toggle(k,title)}</div>`
  }
  function readings(detail){
    const {base,output}=pace(running)
    const names=detail?['基础帧率','1% Low','GPU 占用']:['输出帧率','基础帧 1% Low','显存占用']
    const hints=[detail?'Unity · 示例':running.fg?'含生成帧 · 示例':'Unity · 未插帧','最近 30 秒','整卡 · 示例']
    const values=[detail?base:output,base*.87,detail?72:4.6]
    return `<div class="meters">${names.map((label,i)=>`<div><small>${label}${svg([6,'clock','chip'][i])}</small><b>${monitor?values[i].toFixed(detail&&i===2?0:1):'—'}</b><span>${i===2?(detail?'%':'/ 12 GiB'):'FPS'}</span><small>${monitor?hints[i]:'监控已停止'}${monitor?graph(i):''}</small></div>`).join('')}</div>`
  }
  function graph(i){
    const path=['M0 20L6 19 10 14 14 22 18 17 22 18 28 6 32 13 40 13 46 15 53 11 58 12 65 7 70 14 78 11 86 12','M0 18L9 15 15 17 21 10 28 17 34 15 40 16 48 13 52 19 59 15 65 17 73 11 80 13 86 10','M0 18H15V14H37V15H55V11H72V9H86'][i]
    return `<svg class="spark" viewBox="0 0 88 30" aria-hidden="true"><path d="${path}V30H0Z" stroke="none" fill="currentColor" opacity=".11"/><path d="${path}"/></svg>`
  }
  function home(){
    return readings(false)+`<div class="sectionBar"><strong>常用设置</strong>${action('monitor',monitor?'采样中':'开始监控','green')}${action('page6','查看性能监控 '+svg('right'))}</div>`+
      moduleRow(1,'sr',d.quality,group('渲染引擎',engine('srEngine'))+group('画质档位',quality())+group(sr(d)==='FSR'?'FSR 版本':'模型预设',model()))+
      moduleRow(2,'fg',auto(d)?'自动 · '+d.goal+' FPS':fg(d)+' · '+d.rate,group('插帧引擎',engine('fgEngine'))+group('生成倍率',rate())+group(fgKey(),preset()))+
      moduleRow(3,'nr',d.adapter,group('适配器',select('adapter','适配器',adapters))+group('基础风格',look())+group('处理顺序',order()))
  }
  function summary(n,k,state){
    return box(row(pages[n],toggle(k,pages[n]),'当前运行　'+state,n===1?'实时预览':fgLive(d)?'应用后生效':'需重启'))
  }
  function srPage(){
    return summary(1,'sr',d.sr?sr(d)+' · '+d.quality:'已关闭')+
      box(row('渲染引擎',engine('srEngine',true),'自动模式按示例显卡选择 DLSS。','需重启')+
      row('画质档位',quality(),'更改内部渲染分辨率。','实时预览')+
      row(sr(d)==='FSR'?'FSR 版本':'模型预设',model(),sr(d)==='FSR'?'FSR 4 需 RX 6000 或更新显卡。':'仅 DLSS 可手动选择。',sr(d)==='DLSS'?'应用后生效':'')+
      row('DLSS INT8 加速','关闭（原版 FP16）','仅限 RTX 20 / 30，示例显卡不可用。','需重启'))+
      tip(native()?'原生细节沿用游戏 MSAA，并暂停抖动与锐化。':'可单独使用超分辨率，帧生成和神经渲染独立控制。')
  }
  function fgPage(){
    const {cap,output,rate:mult}=pace(d)
    const limit=!d.pace?'按目标和实际倍率调整基础帧上限。':!d.fg?'开启插帧后生效。':auto(d)?'自动倍率下暂不限帧。':`目标 ${target(d)} FPS · ${mult}× · 基础上限 ${cap} FPS`
    const pacing=select('target','目标输出帧率',['跟随屏幕刷新率','60','90','120','135','144','150','165','180','240','360','自定义'])
    const extra=d.target==='自定义'?`<input class="custom" type="number" data-num="custom" aria-label="自定义目标帧率" min="60" max="480" value="${d.custom}">`:''
    const needRestart=!fgLive(d)||fg(d)==='DLSS'&&d.preset!==boot.preset
    return summary(2,'fg',running.fg?fg(running)+' · '+running.rate:'已关闭')+
      box(row('插帧引擎',engine('fgEngine',true),'FSR 固定为 2×。','需重启')+
      row('生成倍率',rate(),enhanced(d)?'增强版支持 2×–6× 和自动倍率。':'可用倍率取决于设备和运行库。',needRestart?'需重启':'应用后生效')+
      row(fgKey(),preset(true),fg(d)==='XeSS'?'增强版通过 dlssg-to-xefg 运行。':'更换预设需要重新初始化。',fg(d)==='FSR'?'':'需重启')+
      (enhanced(d)?row('自动倍率目标',auto(d)?strip('goal','自动倍率目标',['90','120','144','165','240']):'固定倍率','选择自动后可设置目标 FPS。'):
      row('UI 分离',fg(d)!=='DLSS'?'仅 DLSS 可用':d.preset[0]==='B'?chip('B 自动补层'):toggle('ui','UI 分离'),'分离加载框和左下角菜单。')))+
      box(row('动态基础帧限制',`<div class="pace">${pacing}${extra}${toggle('pace','动态基础帧限制')}</div>`,limit,'实时保存'))+
      tip(d.fg?`示例输出 ${output} FPS · ${needRestart?'应用后可模拟重启加载插帧。':'保持前台，应用后确认倍率。'}`:enhanced(d)?'增强版会停用 SM86 和 DLSS INT8。':fgLive(d)?'已加载插帧，暂停和恢复可在应用后生效。':'打开总开关，选择倍率，再点「应用并保存」。')
  }
  function preview(){
    const image=(old()?d.oldStyle:d.style)==='电影'?'film':'silver'
    return `<div class="portrait"><img alt="NR 对照样图" src="assets/${image}-0.webp"><img alt="" src="assets/${image}-1.webp"><span>样图模拟</span></div>`
  }
  function updatePhoto(){
    const img=root.querySelector('.portrait')
    if(!img)return
    const amount=old()?d.oldBlend:d.amount*d.blend/100
    const strength=old()&&d.mask?d['mix'+region]/100:1
    const tone=old()?d.oldTone*(d.mask?d['tone'+region]/100:1):d.tone
    const structure=old()?d.oldStructure*(d.mask?d['detail'+region]/100:1):d.structure
    img.style.setProperty('--mix',d.nr&&!comparing?Math.min(1,amount*strength/100):0)
    img.style.setProperty('--tone',`brightness(${.8+tone/500}) contrast(${.75+structure/400}) saturate(${old()?1:.4+.006*d.color})`)
    img.lastElementChild.textContent=!d.nr||comparing?'原图':'样图模拟'
  }
  const original=()=>action('original',svg('eye')+'按住看原图','hold')
  function vrRow(){
    return row('旧版 NR · VR（实验）',toggle('legacyVr','旧版 NR · VR'),d.legacyVr?'已保存，下次进入 VR 时启用。Ctrl + F9 切换。':'独立于桌面 NR，进入 VR 后按 Ctrl + F9 切换。','实时保存')
  }
  function nrPanel(){
    const tabs=old()?['风格调节','人物分区','性能与模型']:['风格调节','皮肤与环境','光影与色彩','性能与模型','我的预设','画面对比']
    const active=tabs[tab]||tabs[0]
    let controls=''
    if(active==='风格调节'){
      const presets=`<div class="presets"><strong>推荐预设</strong>${Object.keys(looks).map(k=>`<button data-act="look${k}" aria-pressed="${matchesLook(k)}">${k}</button>`).join('')}${action('clearNr','重置')}</div>`
      controls=(!old()?presets:'')+row('基础风格',look())+(old()?
        range('oldBlend','画面混合')+range('oldTone','局部色调',200)+range('oldStructure','局部结构',200)+row('处理次数',strip('oldPasses','处理次数',['1 次','2 次','3 次'])):
        range('amount','整体强度',200)+range('tone','局部色调',200)+range('structure','局部结构',200)+range('skin','皮肤结构',200,-1))+
        (!slim?tip(old()?'游戏中使用旧版 NR 需本地导入 VamDlssNr 1.0.3。':'皮肤结构设为 -1 时跟随局部结构。可切换窄侧栏对照样图。'):'')
    }else if(active==='人物分区'){
      controls=row('分区控制',toggle('mask','分区控制'))+row('人物分区',select('region','人物分区',regions,regions[region]))+
        range('mix'+region,'强度')+range('tone'+region,'色调',200)+range('detail'+region,'结构',200)+range('soft','边缘柔化',64,0,'px')
    }else if(active==='皮肤与环境'){
      controls=range('skinDetail','皮肤细节')+range('skinColor','皮肤颜色')+range('envDetail','环境细节')+range('envColor','环境颜色')
    }else if(active==='光影与色彩'){
      controls=range('blend','画面混合',200)+range('color','颜色混合')+range('tone','局部色调',200)+range('structure','局部结构',200)
    }else if(active==='性能与模型'){
      controls=(!old()?row('模型',select('nrModel','模型',['INT8 原版','双次合一','INT8 变体','双次合一 B'])):'')+
        row('处理顺序',order())+row('处理次数',strip(old()?'oldPasses':'passes','处理次数',['1 次','2 次','3 次']))+
        (!old()?range('scale','计算比例',200,25)+row('重建方法',select('transfer','重建方法',['经典','残差匹配','光照与颜色','边缘感知'])):vrRow())
    }else if(active==='我的预设'){
      controls=`<div class="slots">${Array.from({length:6},(_,i)=>`<div>预设 ${i+1} · ${slots[i]?.style||'空'} ${action('save'+i,slots[i]?'覆盖':'保存')}${slots[i]?action('load'+i,'读取'):''}</div>`).join('')}</div>`
    }else controls=preview()
    const head=slim?`<div class="nrHead">${select('adapter','适配器',adapters)}${select('tab','调节页',tabs.slice(0,4),active)}</div>`:
      `<div class="nrHead">${toggle('nr','神经渲染')}${strip('adapter','适配器',adapters)}${original()}${action('slim',svg('slim')+'窄侧栏')}</div>
      <div class="subnav">${tabs.map((t,i)=>action('tab'+i,t,t===active?'chosen':'')).join('')}${action('help',svg('help'),'icon','本页说明')}</div>`
    return head+box(controls)
  }
  function monitorPage(){
    const {base,output,rate:mult}=pace(running)
    return `<div class="sectionBar"><strong>总览</strong>${action('monitor',monitor?'停止监控':'开始监控','green')}</div>`+readings(true)+
      box(`<div class="graphTitle"><b>基础帧间隔</b>　${monitor?(1000/base).toFixed(1)+' ms':'—'}<small>模拟采样 · 120 帧</small></div>
        <svg class="history" viewBox="0 0 730 105" preserveAspectRatio="none" aria-hidden="true">${monitor?'<polyline points="'+Array.from({length:120},(_,i)=>i*6.15+','+(95-Math.min(63,900/base)-4*Math.sin(i*8)-2*Math.sin(i*2)-(i===72||i===39?20:0))).join(' ')+'"/>':''}</svg>`)+
      box(row('输出帧率',monitor?output.toFixed(1)+' FPS':'—',monitor?`${base} 基础 FPS × ${mult} = ${output} 输出 FPS`:'监控已停止'))+
      tip('网页只演示读数关系。实测请在游戏里开启监控，使用 PresentMon 采样。')
  }
  function settings(){
    if(page===4)return box(row('RCAS 锐化',toggle('rcas','RCAS 锐化'))+range('sharp','锐化强度')+
      row('超分关闭时也锐化',toggle('standalone','超分关闭时也锐化'))+row('抖动',toggle('jitter','抖动'))+row('自动曝光',toggle('exposure','自动曝光')))+
      tip(native()?'原生细节模式已暂停抖动和 RCAS。':d.rcas&&(d.sr||d.standalone)?'RCAS 已开启。':'RCAS 已暂停。')
    if(page===5)return box(row('独立翻转优化',strip('flip','独立翻转优化',['关闭','自动','强制置顶']))+
      [['fit','无边框全屏适配'],['detect','浮层冲突检测'],['release','失焦时取消置顶'],['resume','回到前台重新优化']].map(([k,t])=>row(t,toggle(k,t))).join(''))+tip(notes[5])
    return box(row('桌面输出相机',strip('camera','桌面输出相机',['自动跟随','手动选择']),!d.sr&&!d.fg&&!d.nr&&!(d.standalone&&d.rcas)?'原生直出 · 未采集画面':'桌面模式 · 3840 × 2160')+
      row('界面动效',toggle('motion','界面动效'))+row('打开面板','F10','在演示区按 F10 可切换面板。')+vrRow()+row('演示设置',action('reset','重置演示'),'恢复本页初始值并清空示例预设。'))+tip('网页不会读取电脑配置，也不会修改游戏文件。')
  }
  const help=[
    '点功能名称进入详细设置。用右侧开关启用，底部可撤销或应用。网页模拟重启只会重新加载本页设置。',
    '从超级性能到超高质量，内部渲染分辨率逐级提升。DLAA 和原生细节使用全分辨率。示例 RTX 4070 SUPER 不支持 FSR 4 和 INT8 开关。',
    'DLSS 支持 2×–4×，FSR 固定 2×。选择 XeSS 增强可用 5×、6× 和自动倍率。目标输出帧率除以固定倍率得到基础帧上限。',
    '选择预设或拖动滑杆，也能点数值直接输入。打开 NR，进入窄侧栏对比样图。旧版 NR 的风格和人物分区独立保存。'
  ]
  function status(){
    const dirty=changed().length, need=pending(d)
    return message||(dirty?`${dirty} 项待应用${need.length?' · 需要重启':''}`:need.length?'已保存 · 等待模拟重启':'设置已保存')
  }
  function footer(){
    const dirty=changed().length, reboot=!dirty&&pending(saved).length>0
    return `<div class="foot">${action('changes',svg('check')+'<span>'+status()+'</span>'+svg('right'),'status '+(dirty||reboot?'warning':''))}${slim?original():action('undo',svg('undo')+(dirty?'撤销更改':'重新读取'))}<button class="apply" data-act="${reboot?'reboot':'apply'}" ${!dirty&&!reboot?'disabled':''}>${reboot?'模拟重启':'应用并保存'}</button></div>`
  }
  function overlay(){
    if(!popup)return ''
    const restart=popup==='restart', info=popup==='help', changes=changed()
    const summary=changes.map(k=>{
      const title=titles[k]
      const fmt=v=>v===true?'开':v===false?'关':v
      return title?`<li>${title}　${fmt(saved[k])} → ${fmt(d[k])}</li>`:''
    }).join('')
    const text=info?help[page]||notes[page]||tour[5][2]:restart?
      `已保存。${pending(saved).join('、')}需要重启 VaM 才能生效。这里可以模拟重启，继续体验。`:
      `${status()}。${summary?'<ul>'+summary+'</ul>':''}${pending(d).length?'重启后生效的项目有 '+pending(d).join('、')+'。':''}`
    return `<div class="shade"><section role="dialog" aria-modal="true" aria-label="操作提示"><h3>${info?'操作说明':restart?'模拟重启 VaM':'设置状态'}</h3><div>${text}</div><div class="end">${action('dismiss',restart?'稍后':'知道了')}${restart?action('reboot','模拟重启','apply'):''}</div></section></div>`
  }
  function sidebar(){
    return `<aside class="rail"><div class="wordmark"><i></i><div>FrameWeave<small>v0.3.3</small></div></div>
    <div class="navItems">${pages.map((t,i)=>(i===1?'<small>图像与渲染</small>':i===5?'<small>性能与系统</small>':'')+action('page'+i,svg(i)+t,i===page?'current':'')).join('')}</div>
    <div class="hardware"><b>${svg('chip')} RTX 4070 SUPER</b><small>3840 × 2160　·　4K</small>${action('page7','DX11 · '+(running.fg||d.nr?'桥接至 DX12':'原生')+svg('right'))}</div></aside>`
  }
  function syncTour(){
    const index=slim?6:page===3?(old()?4:3):tour.findIndex(t=>t[1]===page)
    Array.from($('choices').children).forEach((b,i)=>b.setAttribute('aria-pressed',i===index&&!closed))
    $('description').textContent=closed?'按 F10 或点「打开控制中心」继续。面板会保留刚才的操作。':tour[index]?.[2]||notes[page]
    $('togglePanel').lastElementChild.textContent=closed?'打开面板':'收起面板'
    $('togglePanel').setAttribute('aria-expanded',!closed)
  }
  function draw(newPage=false){
    const focus=document.activeElement
    const focusKey=focus&&root.contains(focus)?['act','toggle','key','select','num','range'].find(k=>focus.dataset[k]):null
    const viewScroll=newPage?0:root.querySelector('.view')?.scrollTop||0
    const subScroll=root.querySelector('.subnav')?.scrollLeft||0
    const navScroll=root.querySelector('.navItems')?.scrollLeft||0
    syncTour()
    root.classList.toggle('minimized',closed)
    root.classList.toggle('slim',slim&&!closed)
    root.classList.toggle('noMotion',!d.motion)
    if(closed){
      root.innerHTML=action('open','<kbd>F10</kbd> 打开控制中心','openPanel')
      return
    }
    const content=[home,srPage,fgPage,nrPanel,settings,settings,monitorPage,settings][page]()
    const zoomed=dialog.open
    const top=`<div class="bar"><strong>${pages[page]}</strong>${page===3&&!slim?chip('DLSS NR'):''}
      ${slim?toggle('nr','神经渲染')+action('undo',svg('undo'),'icon','撤销更改')+action('wide',svg('fit'),'icon','返回完整面板'):
      `<i>DX11</i><i>桌面模式</i>${action('zoom',svg(zoomed?'fit':'zoom'),'icon',zoomed?'退出放大':'放大面板')}`}
      ${action('help',svg('help'),'icon','操作说明')}${action('close',svg('close'),'icon','收起面板')}</div>`
    root.innerHTML=`<div class="console">${slim?preview():sidebar()}<div class="body">${top}<div class="view">${content}</div>${footer()}</div></div>`
    for(const elem of root.querySelectorAll('[data-select],[data-toggle],[data-key],[data-range]')){
      const {select,toggle,key,range}=elem.dataset
      const label=elem.getAttribute('aria-label')||elem.parentNode.getAttribute('aria-label')||elem.labels?.[0]?.textContent
      const setting=select||toggle||key||range
      if(label&&!titles[setting])titles[setting]=/^((mix)|(tone)|(detail))\d$/.test(setting)?regions[+setting.slice(-1)]+' · '+label:label
    }
    if(popup){
      root.insertAdjacentHTML('beforeend',overlay())
      root.querySelector('.console').inert=true
      root.querySelector('.shade button:last-child').focus({preventScroll:true})
    }else if(focusKey){
      const id=focus.dataset[focusKey], choice=focus.dataset.v
      const next=root.querySelector(`[data-${focusKey}="${id}"]${choice?'[data-v="'+choice+'"]':''}`)
      next?.focus({preventScroll:true})
    }
    root.querySelector('.view').scrollTop=viewScroll
    const sub=root.querySelector('.subnav')
    if(sub){
      sub.scrollLeft=subScroll
      const current=sub.querySelector('.chosen')
      if(current.offsetLeft<sub.scrollLeft||current.offsetLeft+current.offsetWidth>sub.scrollLeft+sub.clientWidth)
        sub.scrollLeft=current.offsetLeft-sub.clientWidth/2+current.offsetWidth/2
    }
    const nav=root.querySelector('.navItems')
    if(nav){
      nav.scrollLeft=navScroll
      const current=nav.querySelector('.current')
      if(current.offsetLeft<nav.scrollLeft||current.offsetLeft+current.offsetWidth>nav.scrollLeft+nav.clientWidth)
        nav.scrollLeft=current.offsetLeft-nav.clientWidth/2+current.offsetWidth/2
    }
    updatePhoto()
  }
  function change(k,v){
    message=''
    if(k==='region'){region=regions.indexOf(v);d.mask=true}
    else if(k==='tab'){tab=root.querySelector('[data-select="tab"]').selectedIndex}
    else d[k]=v
    if(k==='adapter'){tab=0;d.nr=true}
    if(k==='srEngine' && !ratings.slice(0,5).includes(d.quality)){
      if(sr(d)!=='DLSS')d.quality='原生 AA'
      else if(d.quality==='原生 AA')d.quality='DLAA'
    }
    if(k==='fgEngine'||k==='xe'){
      if(fg(d)!=='XeSS')d.xe='原版'
      if(fg(d)==='FSR'||(!enhanced(d)&&!['2×','3×','4×'].includes(d.rate)))d.rate='2×'
    }
    if(['pace','target','custom','legacyVr'].includes(k))running[k]=saved[k]=d[k]
    if(k==='pace'||k==='target'||k==='custom')message=changed().length?'限帧已保存 · 另有待应用设置':'限帧已实时保存'
    if(k==='legacyVr')message=changed().length?'VR 已保存 · 另有待应用设置':'VR 开关已单独保存'
    if(page===3 && !['nr','tab','mask','legacyVr'].includes(k))d.nr=true
    draw(k==='tab'||k==='adapter')
    if(v===true)root.querySelector(`[data-toggle="${k}"]`)?.classList.add('touched')
  }
  function navigate(n){
    page=n;tab=0;slim=false;closed=false;popup='';message=''
    draw(true)
  }
  function choose(index){
    const entry=tour[index]
    if(index===3||index===4)d.adapter=index===3?'NVIDIA':'旧版 NR'
    if(index===6){
      slim=true;closed=false;popup='';message=''
      if(page!==3||tab>3)tab=0
      page=3
      d.nr=true
      draw(true)
    }else navigate(entry[1])
  }
  function resize(){
    if(dialog.open){dialog.close();return}
    dialog.prepend(root)
    dialog.showModal()
    draw()
    root.querySelector('[data-act=zoom]')?.focus({preventScroll:true})
  }
  dialog.onclose=()=>{host.prepend(root);draw()}
  dialog.onclick=e=>{if(e.target===dialog)dialog.close()}
  function reset(){
    d={...defaults};saved={...d};boot={...d};running={...d};slots=[];region=1;monitor=true
    navigate(0)
  }
  function run(a){
    message=''
    if(a.startsWith('page'))return navigate(+a.slice(4))
    if(a.startsWith('tab'))tab=+a.slice(3)
    if(a.startsWith('look')){
      const values=looks[a.slice(4)]
      fields.forEach((k,i)=>d[k]=values[i])
      d.nr=true
    }
    if(a.startsWith('save')){
      slots[+a.slice(4)]=Object.fromEntries(fields.map(k=>[k,d[k]]))
      message='预设已保存在本页'
    }
    if(a.startsWith('load'))Object.assign(d,slots[+a.slice(4)],{nr:true})
    switch(a){
      case 'clearNr': fields.forEach(k=>d[k]=defaults[k]);break
      case 'reset':return reset()
      case 'monitor':monitor=!monitor;break
      case 'close':closed=true;if(dialog.open)dialog.close();break
      case 'open':closed=false;break
      case 'zoom':return resize()
      case 'slim':slim=true;if(tab>3)tab=0;d.nr=true;break
      case 'wide':slim=false;break
      case 'changes':case 'help':popup=a;break
      case 'dismiss':popup='';break
      case 'undo':d={...saved};tab=0;break
      case 'apply':
        saved={...d}
        if(pending(saved).length)popup='restart'
        else {running={...saved};message='已应用并保存到本页'}
        break
      case 'reboot':
        boot={...saved};running={...saved};popup=''
        message=boot.fg?'模拟重启完成 · '+pace(running).rate+'× 已生效':'模拟重启完成'
        break
    }
    draw(a.startsWith('tab')||a==='slim'||a==='wide')
  }
  root.addEventListener('click',e=>{
    const el=e.target.closest('button')
    if(e.target.classList.contains('shade'))return run('dismiss')
    if(!el)return
    const {act,toggle,key,v}=el.dataset
    if(act && act!=='original')run(act)
    if(toggle)change(toggle,!d[toggle])
    if(key)change(key,v)
  })
  root.addEventListener('change',e=>{
    const el=e.target
    const {select,num,range}=el.dataset
    if(select)change(select,el.value)
    if(num){
      const value=el.value===''?d[num]:Math.max(+el.min,Math.min(+el.max,Math.round(+el.value)))
      el.value=value
      if(num==='custom')change(num,value)
      else if(d[num]!==value)editSlider(num,value)
    }
    if(range)draw()
  })
  root.addEventListener('input',e=>{
    const el=e.target, key=el.dataset.range||el.dataset.num
    if(!key||key==='custom'||el.value===''||!el.validity.valid)return
    editSlider(key,+el.value)
  })
  function editSlider(key,value){
    const el=root.querySelector(`[data-range="${key}"]`)
    d[key]=value
    el.value=value
    message=''
    if(page===3){
      d.nr=true
      root.querySelector('[data-toggle=nr]').setAttribute('aria-checked','true')
    }
    el.style.setProperty('--fill',(el.value-el.min)*100/(el.max-el.min)+'%')
    const number=root.querySelector(`[data-num="${key}"]`)
    if(Number(number.value)!==value)number.value=value
    root.querySelectorAll('.presets button[aria-pressed]').forEach(b=>b.setAttribute('aria-pressed',matchesLook(b.textContent)))
    number.parentElement.classList.toggle('follow',key==='skin'&&d[key]===-1)
    root.querySelector('.foot').outerHTML=footer()
    updatePhoto()
  }
  function originalState(on){
    if(comparing===on)return
    comparing=on
    if(on&&!root.querySelector('.portrait')){
      root.querySelector('.view').insertAdjacentHTML('beforeend',preview())
      root.querySelector('.portrait').classList.add('peek')
    }
    if(!on)root.querySelector('.peek')?.remove()
    updatePhoto()
  }
  root.addEventListener('pointerdown',e=>{
    const button=e.target.closest('.hold')
    if(button){button.setPointerCapture(e.pointerId);originalState(true)}
  })
  for(const event of ['pointerup','pointercancel','lostpointercapture','blur'])
    window.addEventListener(event,()=>originalState(false))
  root.addEventListener('keydown',e=>{
    if(e.target.matches('.hold')&&[' ','Enter'].includes(e.key)){e.preventDefault();originalState(true)}
    if(e.target.type==='number'&&e.key==='Enter')e.target.blur()
  })
  window.addEventListener('keyup',()=>originalState(false))
  document.addEventListener('keydown',e=>{
    if($('photoDialog').open||e.repeat||e.altKey||e.metaKey||e.shiftKey)return
    const rect=$('gallery').getBoundingClientRect()
    if(!dialog.open&&(rect.top>=innerHeight||rect.bottom<=0))return
    if(e.ctrlKey){
      if(e.key==='F9'&&!closed&&!popup&&root.querySelector('[data-toggle="legacyVr"]')&&!e.target.matches('input,select,textarea,[contenteditable]')){
        e.preventDefault()
        change('legacyVr',!d.legacyVr)
      }
      return
    }
    if(e.key==='F10'){e.preventDefault();popup='';run(closed?'open':'close')}
    if(e.key==='Escape'&&popup){e.preventDefault();run('dismiss')}
    else if(e.key==='Escape'&&!dialog.open&&root.contains(e.target))run(slim?'wide':'close')
  })
  tour.forEach(([name],i)=>{
    const b=document.createElement('button')
    b.textContent=name
    b.onclick=()=>choose(i)
    $('choices').append(b)
  })
  $('resetDemo').onclick=reset
  $('togglePanel').onclick=()=>{popup='';run(closed?'open':'close')}
  document.querySelectorAll('[data-panel]').forEach(link=>link.onclick=()=>choose(Number(link.dataset.panel)-1))
  draw()
})()

const $ = selector => document.querySelector(selector)
const menu = $('#menu')
function toggleMenu(open){
  $('#nav').classList.toggle('open',open)
  menu.setAttribute('aria-expanded',String(open))
}
menu.onclick = () => toggleMenu(menu.getAttribute('aria-expanded') !== 'true')
$('#nav').onclick = () => toggleMenu(false)
document.addEventListener('keydown',event => { if(event.key === 'Escape') toggleMenu(false) })
const reduced=matchMedia('(prefers-reduced-motion:reduce)')
function reveal(el){
  if(!reduced.matches) el.animate([{opacity:.15,transform:'translateY(10px)'},{opacity:1,transform:'none'}],{duration:380,easing:'ease-out'})
}
const panels = [
 ['控制中心','超分、插帧、神经渲染可以独立开关。启动时已开启插帧，控制中心会显示包含生成帧的输出帧率。'],
 ['超分辨率','单独选择 DLSS、FSR 或 XeSS。DLSS 可指定 K、L、M 模型，或按画质档位自动选择。'],
 ['帧生成','先打开总开关，再选择倍率。DLSS-G 支持 A 标准、B 画质优先、C 性能优先。更换预设后需要重启。'],
 ['新版 NR','从写实、动漫、电影或仿旧版开始，分别调节肤色与环境。可以保存六组风格预设。'],
 ['旧版 NR','导入匹配的本地组件后，可调画面混合和六个区域的强度。新旧两套参数分开保存。'],
 ['性能监控','这里显示 Unity 基础帧率和帧时间。等场景载完，保持窗口在前台，点「实测 30 秒」核对插帧倍率。'],
 ['窄侧栏','把面板收在一侧，边调参数边对照原图。图中将旧版 NR 的实机侧栏叠在场景图上，演示布局。']
]
const shot = $('#shot')
function selectPanel(index){
  const [name,desc]=panels[index]
  shot.src='assets/panel-'+(index+1)+'.webp'
  shot.alt=name
  $('#expand').classList.toggle('narrow',index===6)
  reveal(shot)
  $('#description').textContent=desc
  Array.from($('#choices').children).forEach((b,i)=>b.setAttribute('aria-pressed',String(index===i)))
}
panels.forEach(([name],i)=>{
  const button=document.createElement('button')
  button.textContent=name
  button.onclick=()=>selectPanel(i)
  $('#choices').append(button)
})
selectPanel(0)
document.querySelectorAll('[data-panel]').forEach(link=>link.onclick=()=>selectPanel(Number(link.dataset.panel)-1))
const modal=$('dialog')
function zoom(img){
  $('dialog img').src=img.src
  $('dialog img').alt=img.alt
  modal.showModal()
}
$('#expand').onclick=()=>zoom(shot)
$('#heroShot').onclick=()=>zoom($('#heroShot img'))
modal.onclick=()=>modal.close()

const modes=[...$('#modes').children]
const slider=$('.viewer input')
const demo=$('#compare')
const pin=$('.pin')
const timeline=$('#timeline')
const scenes=[
 ['detail','4K 实机截图局部 · DLSS 性能档 · 左右拖动对比','DLSS','DLSS + RCAS',32],
 ['film','4K 实机截图局部 · 电影风格 · NR 计算比例 100%','原图','开启 NR',48],
 ['silver','4K 实机截图局部 · 自然风格 · NR 计算比例 50%','原图','开启 NR',58]
]
let manualMultiplier=false
let active=-1,style=0,multiplier=2,wipe=null,touched=false
function press(container,index){
  Array.from(container.children).forEach((b,i)=>b.setAttribute('aria-pressed',String(index===i)))
}
function split(value){
  slider.value=value
  $('.viewer').style.setProperty('--split',slider.value+'%')
}
slider.oninput=()=>{touched=true;wipe?.cancel();split(slider.value)}
function pinned(){
  return getComputedStyle(pin).position==='sticky'
}
function compare(index){
  const [name,caption,left,right,value]=scenes[index]
  $('#caption').textContent=caption
  $('#leftLabel').textContent=left
  $('#rightLabel').textContent=right
  $('#before').alt=left
  $('#after').alt=right
  $('#before').src='assets/'+name+'-0.webp'
  $('#after').src='assets/'+name+'-1.webp'
  split(value)
  if(!reduced.matches && window.CSS?.registerProperty && !pinned() && index!==0){
    wipe=$('.viewer').animate([{'--split':'95%'},{'--split':value+'%'}],{duration:950,easing:'ease-out'})
  }
}
function renderFrames(n){
  multiplier=n
  press($('#mult'),n-2)
  $('#ratio').textContent=n+'×'
  $('.frames').replaceChildren()
  for(let i=0;i<=n;i++){
    const frame=document.createElement('div')
    frame.className=i===0 || i===n ? 'frame' : 'frame gen'
    frame.style.setProperty('--y',(73-46*i/n)+'%')
    frame.style.setProperty('--wait',i*.11+'s')
    $('.frames').append(frame)
  }
  $('#caption').textContent='两个渲染帧之间插入 '+(n-1)+' 帧 · 仅示意生成帧的位置'
}
function show(index){
  if(active===index)return
  active=index
  touched=false
  wipe?.cancel()
  press($('#modes'),index)
  document.querySelectorAll('.copy article').forEach((el,i)=>el.hidden=i!==index)
  $('.viewer').hidden=index===1
  timeline.hidden=index!==1
  timeline.classList.toggle('active',index===1)
  if(index===1)renderFrames(multiplier)
  else compare(index===0?0:style+1)
  reveal($('.copy'))
  reveal($('.demoMedia'))
}
Array.from($('#mult').children).forEach((b,i)=>b.onclick=()=>{manualMultiplier=true;renderFrames(i+2)})
Array.from($('#styles').children).forEach((b,i)=>b.onclick=()=>{
  style=i
  touched=true
  wipe?.cancel()
  press($('#styles'),i)
  compare(i+1)
  reveal($('.viewer'))
})
function go(index,fromHero=false){
  if(pinned()){
    const dest=demo.offsetTop+(demo.offsetHeight-innerHeight)*[.17,.42,.84][index]
    window.scrollTo({top:dest,behavior:fromHero?'smooth':'instant'})
  }else{
    show(index)
    if(fromHero) demo.scrollIntoView()
  }
}
modes.forEach((button,i)=>button.onclick=()=>go(i))
document.querySelectorAll('[data-mode]').forEach(link=>link.onclick=event=>{
  event.preventDefault()
  go(Number(link.dataset.mode),true)
})
const clamp=n=>Math.max(0,Math.min(1,n))
let scheduled=false
function update(){
  scheduled=false
  if(!reduced.matches && innerWidth>760 && scrollY<innerHeight*1.5){
    $('.product').style.setProperty('--shift',(-Math.round(scrollY*.10))+'px')
    $('.scenery img').style.transform='translateY('+scrollY*.06+'px)'
  }else{
    $('.product').style.removeProperty('--shift')
    $('.scenery img').style.transform=''
  }
  if(!pinned())return
  const progress=clamp((scrollY-demo.offsetTop)/(demo.offsetHeight-innerHeight))
  const index=Math.min(2,Math.floor(progress*3))
  show(index)
  pin.style.setProperty('--progress',progress)
  if(index===1 && !manualMultiplier){
    const n=progress<.49?2:progress<.58?3:4
    if(n!==multiplier)renderFrames(n)
  }
  if(touched || index===1)return
  const local=clamp((progress*3-index)/.49)
  const t=local*local*(3-2*local)
  const target=scenes[index===0?0:style+1][4]
  split(Math.round((index===0?70:88)+(target-(index===0?70:88))*t))
}
function schedule(){
  if(!scheduled)requestAnimationFrame(update)
  scheduled=true
}
show(0)
update()
window.addEventListener('scroll',schedule,{passive:true})
window.addEventListener('resize',schedule)
reduced.addEventListener('change',schedule)

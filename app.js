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
const modal=$('#photoDialog')
$('#heroShot').onclick=()=>{
  const img=$('#heroShot img')
  modal.querySelector('img').src=img.src
  modal.querySelector('img').alt=img.alt
  modal.showModal()
}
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
    const n=2+Math.min(4,Math.floor((progress*3-1)*5))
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

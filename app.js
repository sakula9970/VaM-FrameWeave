const $ = selector => document.querySelector(selector)
const menu = $('#menu')
function toggleMenu(open){
  $('#nav').classList.toggle('open',open)
  menu.setAttribute('aria-expanded',String(open))
}
menu.onclick = () => toggleMenu(menu.getAttribute('aria-expanded') !== 'true')
$('#nav').onclick = () => toggleMenu(false)
document.addEventListener('keydown',event => { if(event.key === 'Escape') toggleMenu(false) })
const panels = [
 ['控制中心','超分、插帧、神经渲染可以独立开关。启动时已开启插帧，控制中心会显示包含生成帧的输出帧率。'],
 ['超分辨率','单独选择 DLSS、FSR 或 XeSS。DLSS 可指定 K、L、M 模型，或按画质档位自动选择。'],
 ['帧生成','先打开总开关，再选择倍率。DLSS-G 支持 A 标准、B 画质优先、C 性能优先。更换预设后需要重启。'],
 ['新版 NR','从写实、动漫、电影或仿旧版开始，分别调节肤色与环境。可以保存六组风格预设。'],
 ['旧版 NR','导入匹配的本地组件后，可调画面混合和六个区域的强度。新旧两套参数分开保存。'],
 ['性能监控','这里显示 Unity 基础帧率和帧时间。等场景载完，保持窗口在前台，点「实测 30 秒」核对插帧倍率。'],
 ['窄侧栏','把面板收在一侧，边调参数边对照原图。这里展示旧版 NR 的头部与头发分区。']
]
const shot = $('#shot')
function selectPanel(index){
  const [name,desc]=panels[index]
  shot.src='assets/panel-'+(index+1)+'.webp'
  shot.alt=name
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
$('#expand').onclick=()=>{
  $('dialog img').src=shot.src
  $('dialog img').alt=shot.alt
  modal.showModal()
}
modal.onclick=()=>modal.close()
const scenes=[
 ['film','电影风格 · NR 计算比例 100% · 处理 1 次','原图','开启 NR'],
 ['silver','自定义自然风格 · NR 计算比例 50% · 残差匹配','原图','开启 NR'],
 ['detail','DLSS 性能档 · 对照开启 RCAS 前后的发丝边缘','DLSS','DLSS + RCAS']
]
const slider=$('.viewer input')
slider.oninput=()=>$('.viewer').style.setProperty('--split',slider.value+'%')
const modes=Array.from($('#modes').children)
modes.forEach((button,i)=>button.onclick=()=>{
  const [scene,caption,left,right]=scenes[i]
  modes.forEach(b=>b.setAttribute('aria-pressed',String(button===b)))
  $('#caption').textContent=caption
  $('#leftLabel').textContent=left
  $('#rightLabel').textContent=right
  $('#before').alt=left
  $('#after').alt=right
  $('#before').src='assets/'+scene+'-0.webp'
  $('#after').src='assets/'+scene+'-1.webp'
  slider.value=50
  slider.oninput()
})
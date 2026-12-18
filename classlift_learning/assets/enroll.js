const courses={
  math:{name:'数学课程',tag:'MATHEMATICS',icon:'π',group:{title:'数学小组课程',copy:'在互动练习与同伴讨论中理解数学概念，建立稳定的解题方法。'},private:{title:'数学一对一课程',copy:'针对学生当前基础与目标，集中讲解薄弱点并安排个性化练习。'},items:['基础巩固与同步提升','解题策略与思维训练','课堂反馈与阶段回顾']},
  english:{name:'英语课程',tag:'ENGLISH',icon:'Aa',group:{title:'英语小组课程',copy:'在阅读讨论、写作分享和真实表达中，与同伴一起提升语言能力。'},private:{title:'英语一对一课程',copy:'根据学生阅读、写作、语法或口语需求，制定专属学习重点。'},items:['阅读理解与文学分析','写作结构与表达训练','词汇、语法与口语运用']},
  coding:{name:'计算机编程',tag:'COMPUTER SCIENCE',icon:'{ }',group:{title:'编程小组课程',copy:'通过合作项目和创意挑战学习编程，在交流中发展计算思维。'},private:{title:'编程一对一课程',copy:'按学生兴趣与经验设计项目，从入门概念逐步实现个人作品。'},items:['Scratch / Python 入门','网页与小游戏项目','算法与逻辑思维']},
  science:{name:'科学课程',tag:'SCIENCE',icon:'⚗',group:{title:'科学小组课程',copy:'通过提问、讨论和探究任务理解科学概念，练习用证据表达观点。'},private:{title:'科学一对一课程',copy:'围绕具体学科难点与考试目标，进行针对性讲解和应用训练。'},items:['生物、化学与物理基础','实验设计与数据解读','科学报告与考试准备']}
};
const formats={group:'小组课程',private:'一对一课程'};
const params=new URLSearchParams(location.search);
let selectedCourse=courses[params.get('course')]?params.get('course'):'math';
let selectedFormat=formats[params.get('format')]?params.get('format'):'group';
const $=selector=>document.querySelector(selector);
function render(){
  const course=courses[selectedCourse],format=course[selectedFormat];
  document.querySelectorAll('[data-course]').forEach(button=>button.classList.toggle('active',button.dataset.course===selectedCourse));
  document.querySelectorAll('[data-format]').forEach(button=>button.classList.toggle('active',button.dataset.format===selectedFormat));
  $('#summary-course').textContent=course.name;$('#summary-format').textContent=formats[selectedFormat];
  $('#detail-tag').textContent=course.tag;$('#detail-title').textContent=format.title;$('#detail-copy').textContent=format.copy;
  $('#detail-list').innerHTML=course.items.map(item=>`<li>${item}</li>`).join('');
  $('#course-input').value=selectedCourse;$('#format-input').value=selectedFormat;
  const standalone=document.body.classList.contains('standalone-enroll');
  $('#language-switch').href=`${standalone?'enroll-standalone-en.html':'enroll-en.html'}?course=${selectedCourse}&format=${selectedFormat}`;
  document.title=`${format.title}报名 | BrightPath Learning`;
  history.replaceState(null,'',`${standalone?'enroll-standalone.html':'enroll.html'}?course=${selectedCourse}&format=${selectedFormat}`);
}
document.querySelectorAll('[data-course]').forEach(button=>button.addEventListener('click',()=>{selectedCourse=button.dataset.course;render();}));
document.querySelectorAll('[data-format]').forEach(button=>button.addEventListener('click',()=>{selectedFormat=button.dataset.format;render();}));
$('#registration-form').addEventListener('submit',event=>{event.preventDefault();const data=new FormData(event.currentTarget);$('#success-copy').textContent=`已完成「${courses[selectedCourse][selectedFormat].title}」的示例报名，学生：${data.get('studentName')}。正式接入后，课程顾问可根据填写信息联系确认。`;document.querySelector('.enrollment-layout').hidden=true;document.querySelector('.enroll-hero').hidden=true;$('#registration-success').hidden=false;scrollTo({top:0,behavior:'smooth'});});
$('#new-registration').addEventListener('click',()=>{$('#registration-form').reset();$('#registration-success').hidden=true;document.querySelector('.enrollment-layout').hidden=false;document.querySelector('.enroll-hero').hidden=false;render();scrollTo({top:0,behavior:'smooth'});});
$('#year').textContent=new Date().getFullYear();render();

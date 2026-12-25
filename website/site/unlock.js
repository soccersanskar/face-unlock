/* FaceNotch hero animation. One clock (t, in ms) drives everything: render(t) is a
   pure function of time, so FaceNotchUnlock.seek(ms) always gives the same frame. */
(function(){
'use strict';
var host=document.getElementById('unlock');if(!host)return;

var LOOP=9400,STILL=3080,N=108;
// key moments
var WIDEN=750,OPEN=960,SCAN0=1650,SCAN1=3650,OK=3680,CLOSE=4720,LIFT=4760,BACK=8300;
// notch sizes, in --u units: width, height, corner radius
var DROP=24.5; // how far the clock moves down to make room for the open notch
var SMALL=[11.5,3.2,1.5],WIDE=[15.5,3.4,1.6],PANEL=[28,28,5.6],INFO=[36,3.2,1.5];

// the visitor's own time and date, so the laptop shows what their computer shows
var NOW=new Date();
function when_(o){return NOW.toLocaleDateString('en-US',o)}
var DAY=when_({weekday:'long',month:'long',day:'numeric'}),SHORT=when_({weekday:'short',month:'short',day:'numeric'}),
    TIME=NOW.toLocaleTimeString([],{hour:'numeric',minute:'2-digit'}).replace(/[^\d:.]/g,'');

/* ---------- markup ---------- */
function shape(){return '<i class="u-disc"></i><i class="u-disc"></i><i class="u-v"></i><i class="u-w"></i>'}
function lines(a){return a.map(function(w,i){return '<span class="u-ln'+(i?'':' u-h')+'" style="width:'+w+'%"></span>'}).join('')}
var icon={
  face:'<path d="M9 13v-1.500a2.500 2.500 0 0 1 2.500-2.500H13M20 9h1.500a2.500 2.500 0 0 1 2.500 2.500V13M24 20v1.500a2.500 2.500 0 0 1-2.500 2.500H20M13 24h-1.500a2.500 2.500 0 0 1-2.500-2.500V20M14 14.300v1.400M19 14.300v1.400M13.500 19q3 2.600 6 0"/>',
  folder:'<path d="M9 12.500v9h15V13.500h-7l-1.800-2.500H9z"/>',
  ring:'<circle cx="16.500" cy="16.500" r="7"/><path d="M16.500 12.500v4l2.800 1.800"/>',
  text:'<path d="M10 12h13M10 16.500h13M10 21h8"/>',
  grid:'<path d="M10 10h4.500v4.500H10zM18.500 10H23v4.500h-4.500zM10 18.500h4.500V23H10zM18.500 18.500H23V23h-4.500z"/>',
  dots:'<path d="M10 20.500l4.500-6 3.500 4 2-2.500 3.500 4.500"/>'
};
function app(k){return '<div class="u-app"><svg viewBox="0 0 33 33" fill="none" stroke="currentColor" stroke-width="1.700" stroke-linecap="round" stroke-linejoin="round">'+icon[k]+'</svg></div>'}

// ticks sit on a rounded square that echoes the app icon, evenly spaced along it
var ticks=(function(){
  var pts=[],M=2880,R=90,n=3.4,i,a,c,s,len=0,out=[];
  function pt(a){c=Math.cos(a);s=Math.sin(a);var k=R*Math.pow(Math.pow(Math.abs(c),n)+Math.pow(Math.abs(s),n),-1/n);return[c*k,s*k]}
  for(i=0;i<=M;i++){a=-Math.PI/2+i/M*2*Math.PI;var p=pt(a);if(i)len+=Math.hypot(p[0]-pts[i-1][0],p[1]-pts[i-1][1]);p[2]=len;pts.push(p)}
  for(i=0,a=1;i<N;i++){
    var want=len*i/N;while(pts[a][2]<want)a++;
    var P=pts[Math.max(0,a-(i?0:1))];
    // outward normal of |x|^n+|y|^n
    var nx=Math.sign(P[0])*Math.pow(Math.abs(P[0]),n-1),ny=Math.sign(P[1])*Math.pow(Math.abs(P[1]),n-1);
    out.push({x:P[0],y:P[1],r:Math.atan2(ny,nx)*180/Math.PI+90});
  }
  return out;
})();

// the keyboard half: flat markup on one plane, so the browser draws it once
var deck=(function(){
  function row(c,ks){return '<div class="u-row'+c+'">'+ks.map(function(k){var p=k.split('|');return '<i'+(p[1]?' style="flex:'+p[1]+'"':'')+'>'+p[0]+'</i>'}).join('')+'</div>'}
  function L(a,s,b){return [].concat(a,s.split(''),b)}
  return '<div class="u-deck"><div class="u-plate"><div class="u-keys">'+row(' u-fn',L(['|1.5'],'            ',['|1.1']))+row('',L('`1234567890-='.split(''),'',['|1.7']))+
   row('',L(['|1.7'],'QWERTYUIOP[]',['\\']))+row('',L(['|2.05'],"ASDFGHJKL;'",['|2.05']))+row('',L(['|2.6'],'ZXCVBNM,./',['|2.6']))+
   row('',['','','','|1.3','|6.1','|1.3','','','',''])+'</div><div class="u-touch"></div><div class="u-spill"></div></div></div>';
})();

host.innerHTML='<div class="u-pin"><div class="u-stage"><div class="u-visual" role="img" aria-label="Animation: a locked computer opens its notch, scans a face and unlocks to the desktop.">'+
'<div class="u-rig"><div class="u-hinge"><div class="u-back"></div><div class="u-back"></div><div class="u-back"></div><div class="u-lid"><div class="u-bezel"><div class="u-screen">'+
 '<div class="u-desk"><div class="u-wall"></div>'+
  '<div class="u-win u-a"><div class="u-bar"></div>'+lines([22,34,30,36,26,32,20])+'</div>'+
  '<div class="u-win u-b"><div class="u-side">'+lines([44,58,50,62,46])+'</div><div class="u-bar"></div><div class="u-main"><div class="u-pic"></div>'+lines([38,92,70])+'</div></div>'+
  '<div class="u-dock">'+['folder','face','text','ring','grid','dots'].map(app).join('')+'</div></div>'+
 '<div class="u-lock"><div class="u-wall"></div><div class="u-vig"></div><div class="u-lit"></div><div class="u-shade"></div><div class="u-edge"></div>'+
  '<div class="u-when"><div class="u-date">'+DAY+'</div><div class="u-clock">'+TIME+'</div></div></div>'+
 '<div class="u-notch"><div class="u-rim">'+shape()+'</div><div class="u-body">'+shape()+'</div>'+
  '<svg class="u-pad" viewBox="0 0 20 20"><path d="M6.300 9V6.600a3.700 3.700 0 0 1 7.400 0V9" fill="none" stroke="currentColor" stroke-width="1.900"/><rect x="4" y="8.700" width="12" height="8.800" rx="2.300" fill="currentColor"/></svg>'+
  '<svg class="u-face" viewBox="-110 -110 220 220"><defs><radialGradient id="u-glow"><stop offset="0" stop-color="#fff" stop-opacity=".3"/><stop offset=".25" stop-color="#eef0f4" stop-opacity=".19"/><stop offset=".6" stop-color="#dfe3ea" stop-opacity=".045"/><stop offset="1" stop-color="#dfe3ea" stop-opacity="0"/></radialGradient></defs>'+
   '<circle class="u-spot" r="64" fill="url(#u-glow)"/>'+
   ticks.map(function(k){return '<g transform="translate('+k.x.toFixed(2)+' '+k.y.toFixed(2)+') rotate('+k.r.toFixed(2)+')"><line class="u-tk" y1="4.500" y2="-4.500"/></g>'}).join('')+
   '<g class="u-g">'+[0,90,180,270].map(function(r){return '<g transform="rotate('+r+')"><path class="u-br" d="M-47-21V-29A18 18 0 0 1-29-47H-21"/></g>'}).join('')+
   '<g class="u-eyes"><path class="u-eye" d="M-17-7.500V7.500"/><path class="u-eye" d="M17-7.500V7.500"/></g><path class="u-mouth"/></g></svg>'+
  '<div class="u-info"><span>'+SHORT+'</span><b>'+TIME+'</b><span class="u-bat">82%<svg viewBox="0 0 39 19"><rect x="1" y="1" width="33" height="17" rx="5" fill="none" stroke="currentColor" stroke-width="1.800" opacity=".55"/><rect x="4" y="4" width="22" height="11" rx="2.600" fill="#fff"/><path d="M36.300 6.800v5.400c2-.7 2-4.700 0-5.400z" fill="currentColor" opacity=".55"/></svg></span></div>'+
 '</div>'+
'</div></div></div></div>'+deck+'<div class="u-end"></div><div class="u-end"></div><div class="u-base"></div></div></div>'+
'<button class="u-btn" type="button"><span><svg class="u-is" viewBox="0 0 10 10"><rect x="1" width="3" height="10" rx="1"/><rect x="6" width="3" height="10" rx="1"/></svg><svg class="u-ip" viewBox="0 0 10 10"><path d="M2 .9v8.200c0 .6.600.9 1.100.6l6.300-4.100a.7.7 0 0 0 0-1.200L3.100.3C2.600 0 2 .3 2 .9z"/></svg></span></button></div></div>';

function $(s){return host.querySelector(s)}
function $$(s){return [].slice.call(host.querySelectorAll(s))}
var stage=$('.u-stage'),btn=$('.u-btn'),lock=$('.u-lock'),lockWall=$('.u-lock .u-wall'),deskWall=$('.u-desk .u-wall'),
 shade=$('.u-shade'),edge=$('.u-edge'),when=$('.u-when'),wa=$('.u-a'),wb=$('.u-b'),dock=$('.u-dock'),
 rim=$('.u-rim'),rimP=$$('.u-rim i'),bodyP=$$('.u-body i'),pad=$('.u-pad'),face=$('.u-face'),spot=$('.u-spot'),
 tk=$$('.u-tk'),br=$$('.u-br'),eyes=$('.u-eyes'),eye=$$('.u-eye'),mouth=$('.u-mouth'),info=$('.u-info');

/* ---------- maths ---------- */
function cl(v){return v<0?0:v>1?1:v}
function seg(t,a,b){return cl((t-a)/(b-a))}
function out(x){return 1-Math.pow(1-x,4)}
function io(x){return x<.5?4*x*x*x:1-Math.pow(-2*x+2,3)/2}
function sm(x){return x*x*(3-2*x)}
function mix(a,b,k){return a+(b-a)*k}
// closed-form damped spring, 0 to 1. f: speed, z: damping (1 = no overshoot)
function spring(ms,f,z){
  if(ms<=0)return 0;var s=ms/1000,w=f*6.2832;
  if(z>=1)return 1-Math.exp(-w*s)*(1+w*s);
  var d=w*Math.sqrt(1-z*z);return 1-Math.exp(-z*w*s)*(Math.cos(d*s)+z*w/d*Math.sin(d*s));
}
var last=new Map();
function set(el,tr,op){
  var c=last.get(el);if(!c)last.set(el,c={});
  if(tr!==null&&c.t!==tr)el.style.transform=c.t=tr;
  if(op!==undefined){op=Math.round(op*1000)/1000;if(c.o!==op){el.style.opacity=c.o=op}}
}
function u(v){return 'calc(var(--u)*'+v.toFixed(3)+')'}
function mv(x,y){return 'translate('+u(x)+','+u(y)+')'}

function draw(p,w,h,r){ // p: disc, disc, vertical bar, horizontal bar
  var k=r/6,x=w/2;
  set(p[0],mv(-x,h-2*r)+' scale('+k.toFixed(4)+')');
  set(p[1],mv(x-2*r,h-2*r)+' scale('+k.toFixed(4)+')');
  set(p[2],mv(-x+r,-1)+' scale('+((w-2*r)/40).toFixed(4)+','+((h+1)/30).toFixed(4)+')');
  set(p[3],mv(-x,-1)+' scale('+(w/40).toFixed(4)+','+((h+1-r)/30).toFixed(4)+')');
}
var SMILE=[-20,10.500,-11.500,20.500,0,20.500,11.500,20.500,20,10.500],
    CHECK=[-33,3,-22,14,-11,25,12,-1,35,-27];

/* ---------- one frame ---------- */
function render(t){
  var i,k;
  // notch
  var a=spring(t-WIDEN,3.2,.62),bw=spring(t-OPEN,2.15,.68),bh=spring(t-OPEN-50,2.15,.74),
      cw=spring(t-CLOSE,2.3,.72),ch=spring(t-CLOSE,2.5,.95),d=spring(t-BACK-60,1.9,.9);
  function tr(j,b,c){return mix(mix(mix(mix(SMALL[j],WIDE[j],a),PANEL[j],b),INFO[j],c),SMALL[j],d)}
  var w=tr(0,bw,cw),h=tr(1,bh,ch),r=Math.min(tr(2,cl(bh),cl(ch)),h/2);
  draw(bodyP,w,h,r);draw(rimP,w+.18,h+.09,r+.09);
  set(rim,null,cl((h-5)/12)*.95);

  // lock glyph and closed-state text
  k=1-seg(t,WIDEN-60,WIDEN+160)+seg(t,8800,9150);
  set(pad,'scale('+mix(.7,1,k).toFixed(3)+')',k);
  k=out(seg(t,CLOSE+380,CLOSE+900))*(1-seg(t,BACK-150,BACK+70));
  set(info,'scale('+mix(.94,1,k).toFixed(4)+')',k);

  // panel content
  var fin=out(seg(t,OPEN+120,OPEN+640)),fo=seg(t,CLOSE,CLOSE+190);
  set(face,'translateY('+u((h-28)/2)+') scale('+(mix(.6,1,fin)*Math.min(1.04,mix(.35,1,h/28))).toFixed(4)+')',cl(fin*1.25)*(1-fo));

  if(t>OPEN&&t<CLOSE+300){
    // the light travels round twice: once to look, once to confirm
    var turn=2*mix(seg(t,SCAN0,SCAN1),sm(seg(t,SCAN0,SCAN1)),.72),
        live=sm(seg(t,SCAN0-120,SCAN0+260))*(1-sm(seg(t,SCAN1-260,SCAN1+60))),
        hi=Math.floor(turn*N)%N,hf=(turn*N)%1,A=ticks[hi],B=ticks[(hi+1)%N],
        hx=mix(A.x,B.x,hf),hy=mix(A.y,B.y,hf),done=t-OK;
    set(spot,'translate('+(hx*.76).toFixed(2)+'px,'+(hy*.76).toFixed(2)+'px)',live);

    for(i=0;i<N;i++){
      var p=i/N,far=Math.min(p,1-p)*2, // 0 at the top, 1 at the bottom
          born=out(seg(t,OPEN+260+far*300,OPEN+620+far*300)),
          behind=turn-p,near=behind-Math.floor(behind),
          tail=turn>0&&behind>=0?Math.exp(-near*7.5):0,
          ahead=Math.exp(-(1-near)*70),
          glow=Math.max(tail,ahead)*live,
          lit=turn>=1+p?1:0,
          flash=done>0?Math.exp(-Math.pow((done-90-far*170)/110,2)):0,
          gone=sm(seg(done,200+far*240,470+far*240)),
          op=Math.min(1,mix(.2,.8,lit)+glow*.95+flash*.6)*born*(1-gone),
          len=(.5+.26*lit+glow*1.15+flash*.8)*born*(1-gone);
      set(tk[i],'translateY('+(glow*3.4-flash*3).toFixed(2)+'px) scaleY('+Math.max(len,.001).toFixed(3)+')',op);
    }

    // the face turns gently to follow the light, then becomes the check
    var m=spring(done,2.35,.74),mc=cl(m),lx=hx/90*live,ly=hy/90*live,q=1-sm(seg(done,0,170));
    for(i=0;i<4;i++){
      k=sm(seg(done,0,260));
      set(br[i],'translate('+(-9*k).toFixed(2)+'px,'+(-9*k).toFixed(2)+'px)',1-k);
    }
    set(eyes,'translate('+(lx*6.5).toFixed(2)+'px,'+(-13.500+ly*4.5+(1-q)*16).toFixed(2)+'px)',q);
    var blink=1-.88*Math.exp(-Math.pow((t-2480)/62,2));
    for(i=0;i<2;i++)set(eye[i],'scaleY('+(blink*mix(.55,1,q)).toFixed(3)+')');
    var c=SMILE.map(function(v,j){return (mix(v+(j%2?ly*4:lx*5.5),CHECK[j],m)).toFixed(2)});
    var path='M'+c[0]+' '+c[1]+'Q'+c[2]+' '+c[3]+' '+c[4]+' '+c[5]+'Q'+c[6]+' '+c[7]+' '+c[8]+' '+c[9];
    if(mouth._d!==path)mouth.setAttribute('d',mouth._d=path);
    set(mouth,'scale('+(1+.06*Math.sin(Math.PI*seg(done,120,620))).toFixed(4)+')');
  }

  // lock screen
  var up=io(seg(t,LIFT,LIFT+1050)),back=sm(seg(t,BACK,BACK+850)),lifted=t>=LIFT+1050;
  if(lifted){set(lock,'translateY(0)',back);set(lockWall,'scale('+mix(1.05,1,back).toFixed(4)+')')}
  else{set(lock,'translateY('+(-103*up).toFixed(3)+'%)',1);set(lockWall,'translateY('+(38*up).toFixed(3)+'%)')}
  var dim=sm(seg(t,OPEN,OPEN+500))*(1-up);
  if(lifted)dim=0;
  set(shade,null,dim*.34);set(edge,null,lifted?0:cl(up*20));
  var low=DROP*bh;
  if(lifted){k=out(seg(t,BACK+200,LOOP));set(when,'translateY('+u(1.4*(1-k))+')',sm(seg(t,BACK+200,BACK+950)))}
  else set(when,'translateY('+u(low-5*up)+') scale('+mix(1,.86,cl(bh)).toFixed(4)+')',1-.12*dim);

  // desktop
  var gone=sm(seg(t,BACK-280,BACK+120));
  function rise(el,at,by){k=spring(t-LIFT-at,1.35,.9)-.45*gone;set(el,'translateY('+u(by*(1-k))+') scale('+mix(.955,1,k).toFixed(4)+')',sm(seg(t,LIFT+at,LIFT+at+200))*(1-gone))}
  rise(wa,150,8);rise(wb,240,11);rise(dock,260,7);
  set(deskWall,'scale('+mix(1.08,1,out(seg(t,LIFT,LIFT+1700))).toFixed(4)+')');
}

/* ---------- clock ---------- */
var t=0,raf=0,prev=0,opened=true,inView=!('IntersectionObserver' in window),
    still=window.matchMedia&&matchMedia('(prefers-reduced-motion: reduce)'),paused=!!(still&&still.matches);
function frame(now){
  raf=requestAnimationFrame(frame);
  t=(t+Math.min(100,Math.max(0,now-prev)))%LOOP;prev=now;render(t);
}
function sync(){
  var run=!paused&&opened&&inView&&!document.hidden;
  if(run&&!raf){prev=performance.now();raf=requestAnimationFrame(frame)}
  if(!run&&raf){cancelAnimationFrame(raf);raf=0}
  stage.classList.toggle('u-off',paused);
  btn.setAttribute('aria-label',paused?'Play animation':'Pause animation');
}
function seek(ms){t=((+ms||0)%LOOP+LOOP)%LOOP;prev=performance.now();render(t)}
function pause(){paused=true;sync()}
function play(){paused=false;sync()}
btn.addEventListener('click',function(){paused?play():pause()});
document.addEventListener('visibilitychange',sync);
if('IntersectionObserver' in window)new IntersectionObserver(function(e){inView=e[e.length-1].isIntersecting;sync()},{threshold:.15}).observe($('.u-screen'));
if(still&&still.addEventListener)still.addEventListener('change',function(){if(still.matches){pause();seek(STILL)}else play();fit()});
// draw a mid-scan frame first so every element has its state, then the real start
if(window.setInterval)setInterval(function(){NOW=new Date();var n=NOW.toLocaleTimeString([],{hour:'numeric',minute:'2-digit'}).replace(/[^\d:.]/g,'');if(n!==TIME){TIME=n;$('.u-clock').textContent=n;$('.u-info b').textContent=n}},5000);
render(STILL);if(!paused){render(0)}else t=STILL;

/* ---------- opening on scroll ---------- */
// o runs from 0 (half shut, seen from the side) to 1 (open, straight on = the flat drawing)
var pin=$('.u-pin'),rig=$('.u-rig'),hinge=$('.u-hinge'),plate=$('.u-deck'),base=$('.u-base'),spill=$('.u-spill'),ends=$$('.u-end'),
    tall=window.matchMedia&&matchMedia('(min-height:520px)'),
    track=false,o=1,aim=1,forced=-1,endY=1,small=false,oraf=0,oprev=0,rew=0;
var visual=$('.u-visual'),lit=$('.u-lit'),P=240,OY=.45,H=62,BASE=1.45,D=61,INSET=3.4;
// start pose: turn, camera height, lid (degrees from upright), width kept free at the sides (%)
var POSE={wide:{yaw:-24,tilt:25,lid:44,fill:86},small:{yaw:-17,tilt:29,lid:42,fill:97}};

// where the turned laptop lands on screen, in % of the width, so it can always be framed whole
function bounds(tilt,yaw,lid,wide,dep){
  var ct=Math.cos(tilt),st=Math.sin(tilt),cy=Math.cos(yaw),sy=Math.sin(yaw),b=[1e9,1e9,-1e9,-1e9],oy=OY*(H+BASE);
  function pt(x,y,z){ // from the middle of the hinge line
    var X=x*cy+z*sy,Z=z*cy-x*sy,Y=y*ct+Z*st;Z=Z*ct-y*st;
    var k=P/(P-Z);X=50+X*k;Y=oy+(H+Y-oy)*k;
    b=[Math.min(b[0],X),Math.min(b[1],Y),Math.max(b[2],X),Math.max(b[3],Y)];
  }
  [-1,1].forEach(function(s){
    pt(s*(50-INSET),-H*Math.cos(lid),H*Math.sin(lid));pt(s*(50-INSET),0,0);
    pt(s*50*wide,0,D*dep);pt(s*50*wide,BASE,D*dep);pt(s*50*wide,BASE,0);
  });
  return b;
}
function pose(p){
  o=p;
  var flat=p>=1;
  stage.classList.toggle('u-3d',!flat);
  if(flat)[visual,rig,hinge,plate,base].concat(ends).forEach(function(e){set(e,'')});
  else{
    var A=small?POSE.small:POSE.wide,R=Math.PI/180,k=1-sm(p),tilt=A.tilt*k,yaw=A.yaw*(1-sm(cl(p/.94))),shut=1-sm(cl(p/.86)),lid=A.lid*shut,
        near=1-sm(seg(p,.3,1)),wide=mix(1,2*(50-INSET)/100+.006,near),dep=Math.max(near,.001);
    var b=bounds(tilt*R,yaw*R,lid*R,wide,dep),w=(b[2]-b[0])/mix(A.fill,100,sm(p)),h=(b[3]-b[1])/(H+BASE),
        s=1/Math.pow((Math.pow(w,14)+Math.pow(h*mix(.82,1,p),14))/(1+Math.pow(mix(.82,1,p),14)),1/14),
        free=H+BASE-s*(b[3]-b[1]);
    set(visual,'translate('+(50-s*(b[0]+b[2])/2).toFixed(3)+'cqw,'+(mix(0,free,.5*sm(p))-s*b[1]).toFixed(3)+'cqw) scale('+s.toFixed(4)+')');
    set(rig,'rotateX('+(-tilt).toFixed(3)+'deg) rotateY('+yaw.toFixed(3)+'deg)');
    set(hinge,'rotateX('+(-lid).toFixed(3)+'deg)');
    set(plate,'scaleX('+wide.toFixed(4)+') rotateX(90deg) scaleY('+dep.toFixed(4)+')');
    set(base,'translateZ(calc(var(--d)*'+dep.toFixed(4)+')) scaleX('+wide.toFixed(4)+')');
    // the two short sides of the keyboard half
    ends.forEach(function(e,i){set(e,'translateX('+(50+(i?50:-50)*wide).toFixed(3)+'cqw) rotateY(-90deg) scaleX('+dep.toFixed(4)+')')});
    set(spill,null,mix(.12,1,shut));set(lit,null,shut);
    set(plate,null,1-seg(p,.86,.97));
  }
  if(opened!==flat){
    opened=flat;
    if(flat){rew=0;if(!paused)seek(0)}else if(t>0){rew=1;kick()}
    sync();
  }
}
function measure(){
  if(!track||!host.offsetHeight)return;
  var W=pin.offsetWidth;small=W<=560;
  H=hinge.offsetHeight/W*100;BASE=base.offsetHeight/W*100;D=small?70:61;INSET=small?2.6:3.4;
  host.style.setProperty('--h',stage.offsetHeight+50+'px');
  var top=parseFloat(getComputedStyle(pin).top)||0,y=host.getBoundingClientRect().top+scrollY,run=host.offsetHeight-pin.offsetHeight;
  endY=Math.max(1,y-top+run*.8);
  scrolled();
}
function scrolled(){if(!track)return;aim=forced>=0?forced:cl(scrollY/endY);kick()}
function kick(){if(!oraf){oprev=performance.now();oraf=requestAnimationFrame(step)}}
function step(now){
  var dt=Math.min(64,Math.max(0,now-oprev));oprev=now;oraf=0;
  if(rew){ // shut again: put the screen back to locked, whatever it was showing
    if(t>=LIFT+1050){t=Math.max(t,BACK-280)+dt*1.4;if(t>=LOOP)t=0}else t=Math.max(0,t-dt*6);
    render(t);if(!t)rew=0;
  }
  if(track&&o!==aim){
    var n=o+(aim-o)*(1-Math.exp(-dt/85));
    pose(Math.abs(aim-n)<.0008?aim:n);
  }
  if(rew||(track&&o!==aim))kick();
}
function fit(){
  var on=!(still&&still.matches)&&(!tall||tall.matches)&&!!(window.CSS&&CSS.supports('transform-style','preserve-3d'));
  if(on!==track){track=on;host.classList.toggle('u-track',on);if(!on){forced=-1;pose(1)}}
  measure();
  if(on&&!fit.did){fit.did=1;pose(aim)} // first paint is already in the right pose
}
function open(p){if(!track)return;forced=p===undefined?-1:cl(+p||0);scrolled();if(forced>=0)pose(aim)}
fit();sync();
addEventListener('scroll',function(){forced=-1;scrolled()},{passive:true});
addEventListener('resize',measure);
if(tall&&tall.addEventListener)tall.addEventListener('change',fit);
if('ResizeObserver' in window){var ro=new ResizeObserver(measure);ro.observe(host);ro.observe(document.body)}
window.FaceNotchUnlock={seek:seek,pause:pause,play:play,open:open,duration:LOOP};

})();

// Genera los SVG de los cuatro puestos con el mismo dibujo de la lamina "VersusD personajes nuevos".
// Cada uno en tres versiones: camiseta negra (base), principal en blanco, secundario en blanco.
const fs = require('fs');
const path = require('path');
const out = process.argv[2];
const CH=[
 {id:'caudillo',num:2,h:300,sh:64,wa:54,hip:48,lg:21,lw:31,aw:27,r:30,skin:'#C98B5F',hair:'buzz',hc:'#2a1c14',prop:'palo',arms:{L:[[-82,-170],[-70,-120]],R:[[78,-196],[70,-250]]}},
 {id:'nueve',num:9,h:336,sh:42,wa:31,hip:31,lg:15,lw:21,aw:17,r:26,skin:'#E0AC7E',hair:'rulos',hc:'#3a2416',prop:'piedra',arms:{L:[[-66,-232],[-96,-262]],R:[[62,-276],[40,-340]]}},
 {id:'diez',num:10,h:270,sh:44,wa:41,hip:39,lg:16,lw:24,aw:19,r:30,skin:'#8D5A3B',hair:'vincha',hc:'#1d140f',prop:'molotov',arms:{L:[[-58,-150],[-40,-118]],R:[[60,-196],[58,-262]]}},
 {id:'wing',num:7,h:312,sh:35,wa:27,hip:27,lg:13,lw:18,aw:14,r:24,skin:'#F1C49A',hair:'gorro',hc:'#2a1c14',prop:'faca',arms:{L:[[-48,-170],[-62,-128]],R:[[52,-160],[78,-128]]}}];
let pal={p:'#000000',s:'#000000'};
const mix=(h,t,a)=>{const n=x=>parseInt(h.slice(x,x+2),16),m=x=>parseInt(t.slice(x,x+2),16);return'#'+[1,3,5].map(i=>Math.round(n(i)*(1-a)+m(i)*a).toString(16).padStart(2,'0')).join('')};
let gid=0;const grads=[];
const G=c=>{const id='g'+(gid++);grads.push(`<linearGradient id="${id}" x1="0" x2="1"><stop offset="0" stop-color="${mix(c,'#fff3dc',.18)}"/><stop offset=".55" stop-color="${c}"/><stop offset="1" stop-color="${mix(c,'#0a0e1a',.28)}"/></linearGradient>`);return`url(#${id})`};
const RIM='stroke="#F4E9D2" stroke-opacity=".55" stroke-width="2"';
const PANTS='#23252e',BOOT='#0d0e12';
function limb(a,b,w,c){return`<line x1="${a[0]}" y1="${a[1]}" x2="${b[0]}" y2="${b[1]}" stroke="${c}" stroke-width="${w}" stroke-linecap="round"/>`}
function hairSvg(c,yh){const r=c.r,k=c.hc;switch(c.hair){
 case'buzz':return`<path d="M${-r*.98} ${yh-3}A${r} ${r} 0 0 1 ${r*.98} ${yh-3}Q0 ${yh-r*.5} ${-r*.98} ${yh-3}Z" fill="${k}"/>`;
 case'rulos':return[[-.7,-.55],[-.3,-.85],[.15,-.9],[.55,-.7],[.85,-.35],[-.9,-.2],[0,-.62]].map(([x,y])=>`<circle cx="${x*r}" cy="${yh+y*r}" r="${r*.36}" fill="${k}"/>`).join('');
 case'vincha':return`<path d="M${-r*.98} ${yh-4}A${r} ${r} 0 0 1 ${r*.98} ${yh-4}Q0 ${yh-r*.45} ${-r*.98} ${yh-4}Z" fill="${k}"/><circle cx="${-r*.95}" cy="${yh-r*.55}" r="${r*.3}" fill="${k}"/><rect x="${-r}" y="${yh-r*.62}" width="${2*r}" height="${r*.22}" rx="${r*.1}" fill="${pal.s}"/>`;
 case'gorro':return`<path d="M${-r*1.05} ${yh-r*.25}Q${-r} ${yh-r*1.25} 0 ${yh-r*1.22}Q${r} ${yh-r*1.25} ${r*1.05} ${yh-r*.25}Z" fill="${G(pal.s)}"/><rect x="${-r*1.1}" y="${yh-r*.42}" width="${r*2.2}" height="${r*.3}" rx="${r*.15}" fill="${pal.p}"/><circle cx="${r*.1}" cy="${yh-r*1.25}" r="${r*.22}" fill="${pal.p}"/>`;
 default:return''}}
function prop(c,hand,front){const[x,y]=hand;switch(c.prop){
 case'palo':return front?'':`<g transform="translate(${x} ${y}) rotate(-28)"><rect x="-6" y="-150" width="12" height="178" rx="6" fill="${G('#8a5a32')}"/><rect x="-10" y="-150" width="20" height="62" rx="10" fill="${G('#7a4c28')}"/><rect x="-7" y="6" width="14" height="18" rx="4" fill="${pal.p}"/></g>`;
 case'piedra':return front?`<g transform="translate(${x} ${y-6})"><path d="M-15 4L-11-11L3-16L15-7L13 9L-2 14Z" fill="${G('#8c877f')}" ${RIM}/><path d="M-6-9L4-12L7-5Z" fill="#c9c3b8"/></g>`:'';
 case'molotov':return front?`<g transform="translate(${x} ${y-4}) rotate(12)"><path d="M-11 18L-11-6Q-11-14-5-17L-5-30L5-30L5-17Q11-14 11-6L11 18Q11 22 7 22L-7 22Q-11 22-11 18Z" fill="${G('#2f7a3c')}" fill-opacity=".95" ${RIM}/><rect x="-5" y="-6" width="10" height="16" fill="#e8dcc0" opacity=".7"/><path d="M-3-30L-6-44L4-40L3-30Z" fill="#e6d8b8"/><path d="M-1-42Q-12-56-2-72Q0-62 6-60Q12-52 3-42Z" fill="#F2B705"/><path d="M0-44Q-5-52 0-62Q2-54 5-52Q6-47 1-44Z" fill="#fff1b8"/></g>`:'';
 case'faca':return front?`<g transform="translate(${x} ${y}) rotate(62)"><rect x="-4" y="-2" width="8" height="20" rx="3" fill="#2b1d14"/><path d="M-4-2L-4-30Q2-36 5-30L4-2Z" fill="${G('#c9ced8')}" ${RIM}/></g>`:'';}return''}
function extras(c,yHip){if(c.prop==='palo')return`<g transform="translate(-62 ${yHip+6})"><rect x="-44" y="-36" width="88" height="66" rx="12" fill="${G(pal.p)}" ${RIM}/><ellipse cx="-44" cy="-3" rx="11" ry="33" fill="#efe6d2"/><rect x="-44" y="-36" width="88" height="9" fill="${pal.s}"/><rect x="-44" y="21" width="88" height="9" fill="${pal.s}"/><path d="M-30-27L-14 21M-2-27L14 21M26-27L42 21" stroke="${pal.s}" stroke-width="3"/></g>`;
 if(c.prop==='piedra')return`<g transform="translate(${c.sh*.7} ${yHip+10})"><path d="M-14-8Q0-16 14-8L12 18Q0 24-12 18Z" fill="${G('#8a6a44')}"/><circle cx="-5" cy="-10" r="6" fill="#8c877f"/><circle cx="5" cy="-11" r="5" fill="#a29c92"/></g>`;return''}
function fig(c,dx,dy,s){
  const h=c.h,yHip=-.47*h,yKnee=-.25*h,ySh=-.78*h,yh=-(h-c.r),P=pal.p,S=pal.s,rim=RIM;
  const sL=[-(c.sh-9),ySh+12],sR=[c.sh-9,ySh+12],aL=c.arms.L,aR=c.arms.R;
  const lean=c.id==='wing'?'skewX(-4)':'';
  let o=`<g transform="translate(${dx} ${dy}) scale(${s})"><ellipse cx="6" cy="2" rx="${c.sh*1.25}" ry="10" fill="#0a0e1a" opacity=".28"/><g transform="${lean}">`;
  o+=prop(c,aR[1],false)+extras(c,yHip);
  for(const sx of[-1,1]){const x=sx*c.lg;
    o+=`<rect x="${x-c.lw/2}" y="${yKnee}" width="${c.lw}" height="${-yKnee-14}" rx="${c.lw/2}" fill="${G(S)}" ${rim}/>`;
    o+=`<rect x="${x-c.lw/2}" y="${yHip+20}" width="${c.lw}" height="${yKnee-yHip-10}" fill="${G(c.skin)}"/>`;
    o+=`<rect x="${x-c.lw/2-3+(sx>0?4:0)}" y="-18" width="${c.lw+10}" height="18" rx="8" fill="${BOOT}"/>`;}
  const ySho=yHip+(yKnee-yHip)*.5;
  o+=`<path d="M${-c.hip} ${yHip-6}L${c.hip} ${yHip-6}L${c.hip+3} ${ySho}L${4} ${ySho}L0 ${yHip+14}L-4 ${ySho}L${-c.hip-3} ${ySho}Z" fill="${G(PANTS)}" ${rim}/>`;
  o+=`<path d="M${-c.sh+10} ${ySh}Q0 ${ySh-7} ${c.sh-10} ${ySh}Q${c.sh+3} ${ySh} ${c.sh} ${ySh+16}L${c.wa} ${yHip}L${-c.wa} ${yHip}L${-c.sh} ${ySh+16}Q${-c.sh-3} ${ySh} ${-c.sh+10} ${ySh}Z" fill="${G(P)}" ${rim}/>`;
  o+=`<text x="${c.sh*.32}" y="${ySh+(yHip-ySh)*.55}" font-family="Anton" font-size="${c.sh*.62}" fill="${S}" text-anchor="middle">${c.num}</text>`;
  for(const[sh,a]of[[sL,aL],[sR,aR]]){o+=limb(sh,a[0],c.aw,S)+limb(a[0],a[1],c.aw*.82,c.skin)+`<circle cx="${a[1][0]}" cy="${a[1][1]}" r="${c.aw*.55}" fill="${c.skin}"/>`;}
  o+=`<rect x="${-c.sh*.55}" y="${ySh-12}" width="${c.sh*1.1}" height="16" rx="8" fill="${S}"/><rect x="${-c.sh*.42}" y="${ySh-2}" width="13" height="${c.h*.17}" rx="4" fill="${S}"/><rect x="${-c.sh*.42}" y="${ySh+c.h*.05}" width="13" height="7" fill="${P}"/><rect x="${-c.sh*.42}" y="${ySh+c.h*.1}" width="13" height="7" fill="${P}"/>`;
  o+=`<rect x="-7" y="${yh+c.r*.7}" width="14" height="${ySh-yh-c.r*.6}" fill="${c.skin}"/><circle cx="0" cy="${yh}" r="${c.r}" fill="${G(c.skin)}" ${rim}/><circle cx="${-c.r*.92}" cy="${yh+3}" r="${c.r*.2}" fill="${c.skin}"/>`;
  o+=`<circle cx="${c.r*.12}" cy="${yh+2}" r="2.8" fill="#0A0E1A"/><circle cx="${c.r*.52}" cy="${yh+2}" r="2.8" fill="#0A0E1A"/><path d="M${c.r*.02} ${yh-7}l8-2M${c.r*.44} ${yh-9}l8 1" stroke="#0A0E1A" stroke-width="2.4" stroke-linecap="round"/><path d="M${c.r*.2} ${yh+c.r*.5}q6 2 11-1" stroke="#0A0E1A" stroke-width="2.2" fill="none" stroke-linecap="round"/>`;
  o+=hairSvg(c,yh)+prop(c,aR[1],true);
  return o+'</g></g>';}
const variants={base:['#000000','#000000'],p:['#ffffff','#000000'],s:['#000000','#ffffff']};
CH.forEach((c,i)=>{for(const[v,[p,s]]of Object.entries(variants)){pal={p,s};gid=0;grads.length=0;
  const f=fig(c,160,370,1.02);
  const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="640" height="760" viewBox="0 0 320 380"><defs>${grads.join('')}</defs>${f}</svg>`;
  const html=`<!doctype html><html><head><style>@font-face{font-family:Anton;src:url(Anton-Regular.ttf)}html,body{margin:0;background:transparent}svg{display:block}</style></head><body>${svg}</body></html>`;
  fs.writeFileSync(path.join(out,`${i}_${v}.html`),html);}});
console.log('ok');

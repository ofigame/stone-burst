// Modüler temanın kenar parçasından dikişsiz kenar + kenarla aynı kesitte gönyeli dış/iç köşe üretir.
// Kullanım: node autoframe.js <kaynak_kenar.png> <hedef_klasör>
const {execFileSync}=require("child_process");
const [src,dir]=process.argv.slice(2);
const [W,H]=execFileSync("ffprobe",["-v","error","-show_entries","stream=width,height","-of","csv=p=0",src]).toString().trim().split(",").map(Number);
const x0=Math.round(W*0.2),cw=Math.round(W*0.6);
// 1) Dikişsiz kenar: uçlardaki kapak/perçin atılır, orta %60 genişliğe yayılır.
execFileSync("ffmpeg",["-y","-v","error","-i",src,"-vf",`crop=${cw}:${H}:${x0}:0,scale=${W}:${H}:flags=lanczos`,dir+"/edge_auto.png"]);
const E=execFileSync("ffmpeg",["-v","error","-i",dir+"/edge_auto.png","-f","rawvideo","-pix_fmt","rgba","-"],{maxBuffer:1e8});
const px=(row,col,o,i)=>{col=((col%W)+W)%W;E.copy(o,i*4,(row*W+col)*4,(row*W+col)*4+4);};
const save=(o,f)=>execFileSync("ffmpeg",["-y","-v","error","-f","rawvideo","-pix_fmt","rgba","-s",H+"x"+H,"-i","-",f],{input:o});
// 2) Dış köşe (KD taban; sol alt = hücre köşesi; dış taraf üst ve sağ): üst bant satır=y, sağ bant satır=H-1-x, gönye.
const oc=Buffer.alloc(H*H*4);
for(let y=0;y<H;y++)for(let x=0;x<H;x++){const rt=y,rr=H-1-x;if(rt<=rr)px(rt,Math.round(W*0.3)+x,oc,y*H+x);else px(rr,Math.round(W*0.3)+(H-1-y),oc,y*H+x);}
save(oc,dir+"/corner_outer_auto.png");
// 3) İç köşe (GD taban; sağ alt = iç köşe noktası): alt bant satır=y, sağ bant satır=x, gönye satır=max.
const ic=Buffer.alloc(H*H*4);
for(let y=0;y<H;y++)for(let x=0;x<H;x++){if(y>=x)px(y,Math.round(W*0.3)+x,ic,y*H+x);else px(x,Math.round(W*0.3)+y,ic,y*H+x);}
save(ic,dir+"/corner_inner_auto.png");
console.log(dir,W+"x"+H,"ok");

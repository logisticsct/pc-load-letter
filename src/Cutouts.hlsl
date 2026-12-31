// The 3D tests of the Pepe, Soyjak and Boomer skins: pictures cut out, given thickness and lit, with everything around them, found by marching along each ray.
// Compiled ahead of time into Shaders/PepePS.cso, SoyjakPS.cso and BoomerPS.cso (Windows) and mac/Shaders/*.spv (Mac and Linux, without Boomer so far).
cbuffer Frame : register(b0)
{
    float Time; uint PassNo; uint FrameNo; float TexSize;
    float Weight; float Res; float Seed; float Pad;
    float3 Glow; float Style;
};
Texture2D CaseTex : register(t0);   // the big textures that fill the video memory: A = clouds
Texture2D FloorTex : register(t1);
Texture2D Pics : register(t2);      // the cut-outs: RGB = colour, A = distance to the edge, 0.5 on it
SamplerState Wrap : register(s0);

static const float PI = 3.14159265;
static float T;      // the slow turn, 0 to 1
static float Now;    // seconds, starting over every hour
static float Far;    // how far this ray has gone, to pick how fine a texture to read

float2 spin(float2 p, float a) { float s, c; sincos(a, s, c); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }
float wrapped(float a, float b) { return a - b * floor(a / b); }
float h1(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 43758.5); }
float2 un(float2 a, float2 b) { return a.x < b.x ? a : b; }
float ext(float d, float z, float h, float r) { float2 w = float2(d + r, abs(z) - h + r); return min(max(w.x, w.y), 0) + length(max(w, 0)) - r; }
float4 Cut(float2 uv) { return Pics.SampleLevel(Wrap, uv, 0); }
float Stone(float2 uv)
{
    float lod = log2(max(TexSize * Far * 0.6 / Res / 8, 1));
    return CaseTex.SampleLevel(Wrap, uv, lod).a * 0.55 + FloorTex.SampleLevel(Wrap, uv.yx * 1.7 + 0.3, lod + 0.77).a * 0.45;
}

namespace PepeScene
{
float bxd(float3 p,float3 b){float3 q=abs(p)-b;return length(max(q,0.))+min(max(q.x,max(q.y,q.z)),0.);}
float cap(float3 p,float3 a,float3 b,float ra,float rb){float3 q=p-a,d=b-a;float h=clamp(dot(q,d)/dot(d,d),0.,1.);return length(q-d*h)-lerp(ra,rb,h);}
float sm(float a,float b,float k){float h=max(k-abs(a-b),0.)/k;return min(a,b)-h*h*k*.25;}
static const float2 SZ=float2(2.75,2.658);
float lift(){return 1.12+.07*sin(T*2.*PI);}
float2 uvB(float2 p,float c){float2 q=clamp(float2(p.x/SZ.x+.5,p.y/SZ.y),.002,.998);return float2((q.x+c)/4.,(1.-q.y)*580./1180.);}
float blink(){return step(.80,T)*step(T,.822);}
float3 A(float3 p){p.y-=lift();p.x-=.05;p.xz=spin(p.xz,.50*sin(T*2.*PI)-.03);return p;}
float2 hand(float2 p){float a=T*6.*PI;p-=float2(.055*sin(a)-.02,.035*cos(a)-.02);float2 c=float2(.9,.2);return c+spin((p-c),-(.05*sin(a+.6)));}
float2 bx(float2 p){return max(abs(p-float2(0,SZ.y*.5))-SZ*.5,0.);}
float sd(float2 p,float c){float2 o=bx(p);float s=(.502-Cut(uvB(p,c)).a)*.244;return length(o)>0.?length(o)+max(s,0.):s;}
static const float RN=11.,RR=2.45;
float4 ring(float3 p,float n,float rad,float sp){float k=2.*PI/n,s=atan2(p.x,p.z)/k-sp;float id=floor(s+.5),b=(id+sp)*k;return float4(cos(b)*p.x-sin(b)*p.z,p.y,sin(b)*p.x+cos(b)*p.z-rad,wrapped(id+n,n));}
float2 uvRun(float3 q,float id){float f=wrapped(floor(Now*24.)+floor(id*4.7),14.);float2 c=clamp(float2(q.x/.54+.5,(q.y+.01)/.84),.004,.996);return float2((c.x+wrapped(f,7.))/7.*1344./2400.,(580.+(floor(f/7.)+1.-c.y)*300.)/1180.);}
static const float WN=16.,WR=3.55;
float bow(float id){float t=frac(Now/9.+.06*h1(float2(id,3.)));return smoothstep(.12,.40,t)*smoothstep(.95,.66,t);}
float2 man(float3 p,float id){float b=bow(id),k=.92+.16*h1(float2(id,1.));p/=k;float sx=abs(p.x);float3 s=float3(sx,p.yz);
 float robe=cap(s,float3(.075,.07,.16),float3(.085,.075,-.13),.080,.085);
 float3 hip=float3(0,.17,.13);float3 q=p-hip;q.yz=spin(q.yz,-1.38*b);float3 qs=float3(abs(q.x),q.yz);
 robe=sm(robe,length(p-float3(0,.15,.12))-.125,.08);robe=sm(robe,cap(q,float3(0,0,0),float3(0,.30,0),.115,.105),.08);robe=sm(robe,cap(qs,float3(0,.33,0),float3(.115,.32,0),.06,.05),.05);
 float3 el=lerp(float3(.19,.42,-.10),float3(.17,.46,-.09),b),ha=lerp(float3(.15,.62,-.12),float3(.13,.66,-.10),b);
 float arm=min(cap(qs,float3(.125,.32,0),el,.042,.034),cap(qs,el,ha,.034,.026));arm=min(arm,length(qs-ha-float3(0,.02,0))-.036);
 float neck=cap(q,float3(0,.33,0),float3(0,.42,0),.042,.04);float3 hc=float3(0,.495,-.005);float head=length((q-hc)*float3(1.08,.92,1.))-.082;
 float hair=max(length((q-hc-float3(0,.012,.014))*float3(1.02,.95,1.))-.093,-(q.z+.030-(q.y-.50)*.35));hair=min(hair,max(length((q-float3(0,.44,.055)))-.075,q.z-.10));
 float band=max(abs(length((q-hc)*float3(1.02,.95,1.))-.094)-.006,abs(q.y-.525)-.012);float col=max(abs(length((q-float3(0,.325,0)).xz)-.085)-.03,abs(q.y-.355+.25*length(q.xz))-.022);
 float2 r=float2(robe,60.);r=un(r,float2(min(min(arm,neck),head),61.));r=un(r,float2(hair,62.));r=un(r,float2(min(band,col),63.));r.x*=k*.80;return r;}
float altar(float3 p){float3 q=p;float d=bxd(q-float3(0,.12,0),float3(1.75,.12,1.35));d=min(d,bxd(q-float3(0,.36,0),float3(1.42,.12,1.05)));d=min(d,bxd(q-float3(0,.62,0),float3(1.10,.14,.75)));d=min(d,bxd(q-float3(0,.78,0),float3(1.20,.035,.85)));return d-.012;}
float temple(float3 p){p.z+=5.2;float bb=bxd(p-float3(0,1.9,0),float3(5.2,2.1,1.2));if(bb>.8)return bb-.3;
 p.y*=1.18;float x=clamp(floor(p.x/1.42+.5),-3.,3.);float3 q=p;q.x-=x*1.42;float r=length(q.xz);
 float c=max(r-(.27-.02*q.y+.012*cos(atan2(q.x,q.z)*12.)),abs(q.y-1.45)-1.45);c=min(c,max(r-(.27+.30*smoothstep(2.35,2.95,q.y)),abs(q.y-2.62)-.33));c=min(c,max(r-.36,abs(q.y-.10)-.10));
 float d=c*.8;d=min(d,bxd(p-float3(0,3.13,0),float3(4.75,.20,.55)));d=min(d,bxd(p-float3(0,3.42+.0,0),float3(4.95+.0,.09,.72)));d=min(d,bxd(p-float3(0,.02,0),float3(5.,.10,1.)));
 float3 g=p;g.x=abs(g.x)-0.;return d*.85;}
float obel(float3 p){p.x=abs(p.x)-3.42;p.z+=2.6;float w=.24-.035*p.y;float d=max(max(abs(p.x),abs(p.z))-w,p.y-2.9);d=max(d,dot(float2(max(abs(p.x),abs(p.z)),p.y-3.15),normalize(float2(1.,.55))));return min(d*.85,bxd(p-float3(0,.12,0),float3(.36,.12,.36)));}
float bowl(float3 p){p.x=abs(p.x)-2.05;p.z-=.55;float d=cap(p,float3(0,0,0),float3(0,.62,0),.05,.035);return min(d,max(abs(length(p-float3(0,.86,0))-.20)-.018,p.y-.82));}
float flame(float3 p,out float n){n=0.;p.x=abs(p.x)-2.05;p.z-=.55;p.y-=.86;p.x+=.05*sin(p.y*9.-Now/4.5*2.*PI*6.)*smoothstep(0.,.4,p.y);p.z+=.04*cos(p.y*8.-Now/4.5*2.*PI*5.)*smoothstep(0.,.4,p.y);return (length(float3(p.x,p.z,0.))+max(p.y,0.)*.26-.145+4.*min(p.y+.02,0.)*min(p.y+.02,0.)*3.*(1.+.12*sin(Now/4.5*2.*PI*9.)))*.6;}
float pyr(float3 p,float h){p.xz=abs(p.xz);if(p.z>p.x)p.xz=p.zx;return dot(float2(p.x,p.y-h),normalize(float2(1.,.80)));}
static const float3 P1=float3(-4.9,0,-13.5),P2=float3(5.3,0,-14.5),P3=float3(-.6,0,-25.);
float2 map(float3 p){
// Cheap things first; each costly one only where its surroundings are nearer than what was found so far
 float2 r=float2(p.y,9.);
 [branch] if(p.z<-5.)r=un(r,float2(min(pyr(p-P1,5.3),min(pyr(p-P2,5.7),pyr(p-P3,7.3))),8.));
 else r=un(r,float2(max(-p.z-8.,1.),8.));
 [branch] if(bxd(p-float3(0,1.9,-5.2),float3(5.2,2.1,1.2))<r.x)r=un(r,float2(temple(p),7.));
 [branch] if(bxd(float3(abs(p.x)-3.42,p.y-1.6,p.z+2.6),float3(.36,1.6,.36))*.85<r.x)r=un(r,float2(obel(p),7.5));
 [branch] if(bxd(p-float3(0,.42,0),float3(1.77,.42,1.37))<r.x)r=un(r,float2(altar(p),7.2));
 float bf=length(float3(abs(p.x)-2.05,p.y-.7,p.z-.55))-.95;
 [branch] if(bf<r.x){[branch] if(bf>.25)r=un(r,float2(bf,10.));else{float n;r=un(r,float2(bowl(p),6.5));r=un(r,float2(flame(p,n),10.));}}
 float3 q=A(p);float bb=max(length(bx(q.xy)),abs(q.z)-.65);
 [branch] if(bb-.1<r.x){[branch] if(bb>.3)r=un(r,float2(bb-.1,1.));else{r=un(r,float2(ext(sd(q.xy,0.),q.z,.22,.05),1.));r=un(r,float2(ext(sd(q.xy,2.),q.z-.26,.08,.05),2.));r=un(r,float2(ext(sd(hand(q.xy),3.),q.z-.45,.10,.05),3.));}}
 float l=length(p.xz);
 float rr=max(abs(l-RR)-.22,p.y-.95);
 [branch] if(rr<r.x){[branch] if(rr>.15)r=un(r,float2(rr,5.));else{float4 u=ring(p,RN,RR,Now/4.5);float2 oo=max(abs(u.xy-float2(0,.42))-float2(.27,.42),0.);float s=(.502-Cut(uvRun(u.xyz,u.w)).a)*.168;r=un(r,float2(ext(length(oo)>0.?length(oo)+max(s,0.):s,u.z,.04,.012)*.85,5.));}}
 float wr=max(abs(l-WR)-.72,p.y-.95);
 [branch] if(wr<r.x){[branch] if(wr>.2)r=un(r,float2(wr,60.));else{float4 u=ring(p,WN,WR,.5);float ub=bxd(u.xyz-float3(0,.36,-.18),float3(.27,.36,.56));[branch] if(ub>.12)r=un(r,float2(ub,60.));else r=un(r,man(u.xyz,u.w));}}
 return r;}
float3 nor(float3 p,float e){float3 n=0;[loop] for(int i=0;i<4;i++){float3 k=2.*float3(((i+3)>>1)&1,(i>>1)&1,i&1)-1.;n+=k*map(p+k*e).x;}return normalize(n);}
float sh(float3 o,float3 d){float t=.04,s=1.;[loop] for(int i=0;i<48;i++){float2 m=map(o+d*t);float h=m.y>9.5?.5:m.x;s=min(s,9.*h/t);t+=clamp(h*.9,.02,.45);if(s<.005||t>7.)break;}return smoothstep(0.,1.,s);}
float ao(float3 p,float3 n){float a=0.,k=1.;[loop] for(int i=1;i<5;i++){float h=.07*float(i);a+=(h-map(p+n*h).x)*k;k*=.7;}return clamp(1.-1.3*a,0.,1.);}
float3 sky(float2 u){float3 c=lerp(float3(.004,.010,.030),float3(.02,.10,.085),smoothstep(.5,-.05,u.y));
 float2 v=u-float2(.0,.13);float an=atan2(v.y,v.x),l=length(v);float ry=.5+.5*sin(an*16.+T*2.*PI);ry*=.6+.4*sin(an*7.-T*2.*PI);c+=float3(.95,.75,.18)*pow(ry,2.)*.55*exp(-l*2.6)+float3(.35,1.,.35)*.30*exp(-l*4.);
 float2 g=u*7.,id=floor(g);[loop] for(int j=-1;j<2;j++)[loop] for(int i=-1;i<2;i++){float2 k=id+float2(i,j);float2 a=k+.5+.38*sin(float2(h1(k),h1(k+9.))*6.28+2.*PI*T);float q=length(g-a);c+=float3(.10,.9,.38)*.004/(q*q+.004)*h1(k+3.);
  [loop] for(int e=0;e<2;e++){float2 k2=k+(e==0?float2(1,0):float2(0,1));float2 b=k2+.5+.38*sin(float2(h1(k2),h1(k2+9.))*6.28+2.*PI*T);float2 z=g-a,d=b-a;float y=clamp(dot(z,d)/dot(d,d),0.,1.);c+=float3(.03,.26,.14)*smoothstep(.03,.0,length(z-d*y))*step(.35,h1(k+k2));}}
 return c;}
float glyph(float2 p){float2 id=floor(p);p=frac(p)-.5;float k=floor(h1(id)*6.),d;
 if(k<1.)d=abs(length(p*float2(1.,1.7))-.26)-.05;else if(k<2.)d=min(abs(p.x)-.05+step(.34,abs(p.y)),abs(length(p-float2(0,.16))-.13)-.05);else if(k<3.)d=abs(p.y-.12*sin(p.x*18.))-.05+step(.36,abs(p.x));else if(k<4.)d=max(abs(p.x)+p.y*.55-.2,-p.y-.28);else if(k<5.)d=min(length(p-float2(0,.12))-.13,max(abs(p.x)-.05,abs(p.y+.12)-.2));else d=min(abs(abs(p.x)-.18)-.05,abs(p.y)-.05)+step(.34,max(abs(p.x),abs(p.y)));
 return smoothstep(.04,-.02,d);}
float fbm(float2 p){return Stone(p/8.);}
// The light of one bowl of fire. Not a loop: the way to Vulkan turned a loop of two into one that never ended
float fire(float3 p,float3 n,float side){float3 g=float3(2.05*side,1.1,.55)-p;float gd=dot(g,g);return (.35+.65*max(dot(n,normalize(g)),0.))/(1.+gd*1.8)*(1.+.1*sin(Now*4.*PI+side+1.));}
// The haze around a flame, from how near this ray passes it, and none behind whatever stands in front
float glow(float3 o,float3 d,float side,float end){float3 g=float3(2.05*side,1.12,.55)-o;float k=dot(g,d),q=max(length((g-d*k)*float3(1,.7,1))-.10,0.);return .022/(q*q*3.+.035)*smoothstep(1.2,.5,q)*smoothstep(-.5,.1,end-k);}
float3 shade(float2 u){
 float3 o=float3(0,3.7,10.4),w=normalize(float3(0,1.72,0)-o),a=normalize(cross(w,float3(0,1,0))),b=cross(a,w),d=normalize(u.x*a+u.y*b+1.62*w);
 float t=3.5,m=0.;[loop] for(int i=0;i<200;i++){float3 p=o+d*t;float2 h=map(p);if(h.x<.0008*t){m=h.y;break;}t+=h.x*.82;if(t>42.)break;}
 float3 bg=0,c;[branch] if(m==0.||t>13.)bg=sky(u);
 if(m==0.){c=bg;}else{
 Far=t;float3 p=o+d*t,n=nor(p,m>50.?.002:.003),L=normalize(float3(-.50,.80,.80)),alb=((float3)(.02)),e=((float3)(0));float sp=.0;bool st=false;
 float3 sand=float3(.40,.25,.12);
 if(m>50.){float id=ring(p,WN,WR,.5).w;float v=h1(float2(id,7.));alb=m<60.5?(v<.4?float3(.78,.72,.60):v<.7?float3(.70,.55,.30):float3(.35,.50,.42)):m<61.5?lerp(float3(.17,.075,.035),float3(.50,.27,.15),h1(float2(id,2.))):m<62.5?((float3)(.012)):float3(.95,.60,.10);sp=m>62.5?1.:.0;st=true;}
 else if(m>9.5){alb=((float3)(0));float y=p.y-.86;e=lerp(float3(3.,1.9,.55),float3(2.2,.35,.03),smoothstep(-.05,.36,y));}
 else if(m>8.5){float2 g=abs(frac(p.xz*.8)-.5);float j=smoothstep(.035,.0,.5-max(g.x,g.y));alb=sand*(.42+.5*fbm(p.xz*3.));alb*=1.-.4*j;e=float3(.05,1.,.42)*(j*.45+.10*smoothstep(.16,0.,.5-max(g.x,g.y)));st=true;}
 else if(m>7.9){bool i1=pyr(p-P1,5.3)<.05,i2=pyr(p-P2,5.7)<.05;float3 q=p-(i1?P1:i2?P2:P3);float3 nc=i1?float3(.15,1.,.35):i2?float3(.1,.55,1.):float3(1.,.72,.15);
  float k=abs(abs(q.x)-abs(q.z)),row=floor(p.y*2.2);float2 bk=float2((abs(q.x)>abs(q.z)?q.z:q.x)*1.1+.5*wrapped(row,2.),p.y*2.2);float2 fb=abs(frac(bk)-.5);alb=sand*(.55+.4*h1(floor(bk)+3.))*(1.-.45*smoothstep(.43,.5,max(fb.x,fb.y)));e=nc*(smoothstep(.10,.0,k)*1.5+.25*smoothstep(.6,.0,k));}
 else if(m>6.9){alb=sand*(.75+.5*fbm(p.xy*4.+p.z));st=true;float gl=0.;
  if(m<7.1){float3 q=p+float3(0,0,5.2);q.y*=1.18;if(q.y>2.95&&q.y<3.31)gl=glyph(float2(q.x*3.1,(q.y-2.95)*2.9));else if(q.y<2.3&&q.y>.3){float x=clamp(floor(q.x/1.42+.5),-3.,3.);float an=atan2(q.x-x*1.42,q.z);gl=abs(an)<.55?glyph(float2(an/1.1+.5+x*7.,q.y*3.4)):0.;alb*=1.-.35*smoothstep(.9,1.,cos(an*12.));}}
  else if(m<7.3){if(abs(n.z)>.8){float y=p.y;gl=y<.24?glyph(float2(p.x*4.6,y*4.2)):y<.48?glyph(float2(p.x*4.6+9.,(y-.24)*4.2)):y<.74?glyph(float2(p.x*4.4+20.,(y-.49)*4.)):0.;}}
  else if(abs(n.z)>.6&&p.y>.3&&p.y<2.75){float x=abs(p.x)-3.42;gl=abs(x)<.13?glyph(float2(x/.26+.5+sign(p.x)*3.,p.y*3.8)):0.;}
  float pul=.65+.35*sin(p.x*1.5+p.y*2.-T*4.*PI);alb*=1.-.6*gl;e=float3(.10,1.25,.40)*gl*pul*(m<7.1?.8:1.);}
 else if(m>6.){alb=float3(.55,.33,.08);sp=1.;st=true;}
 else if(m>4.5){float4 r=ring(p,RN,RR,Now/4.5);float f=abs(dot(n,normalize(float3(p.x,0,p.z))));alb=lerp(((float3)(.012)),pow(Cut(uvRun(r.xyz,r.w)).rgb,((float3)(2.2))),smoothstep(.5,.7,f));st=true;}
 else {float3 q=A(p),z=A(p+n*.01)-q;z=normalize(z);float f=smoothstep(.62,.80,z.z);sp=.6;float2 v=m<1.5?uvB(q.xy,blink()):m<2.5?uvB(q.xy,2.):uvB(hand(q.xy),3.);float3 side=m>1.5&&m<2.5?float3(.17,.03,.0):float3(.045,.17,.004);alb=lerp(side,pow(Cut(v).rgb,((float3)(2.2))),m<1.5&&q.z<0.?0.:f)*1.55;}
 float s=0.,nl=max(dot(n,L),0.),A0=1.;[branch] if(t<18.){A0=ao(p,n);[branch] if(nl>0.)s=sh(p+n*.012,L);}else s=1.;float3 h=normalize(L-d);
 c=alb*(nl*s*(m<4.?float3(1.25,1.12,.92):float3(.62,.66,.74))+A0*float3(.13,.21,.25)*(m<4.?1.6:1.))+e;c+=sp*.25*pow(max(dot(n,h),0.),60.)*s;
 if(st){float3 g=float3(0,lift()+1.1,.3)-p;float gd=dot(g,g);c+=alb*float3(.45,1.5,.35)*max(dot(n,normalize(g)),0.)*3.2/(1.+gd)*A0;}
 if(m<9.5||m>50.)c+=alb*float3(2.2,.95,.25)*(fire(p,n,-1.)+fire(p,n,1.));
 if(m<4.)c+=float3(.95,.75,.2)*pow(max(dot(n,normalize(float3(.8,.35,-.6))),0.),2.)*.45+float3(.1,.9,.4)*pow(max(dot(n,normalize(float3(-.9,.2,-.4))),0.),2.)*.4+alb*float3(.2,1.,.4)*max(-n.y,0.)*.5;
 c=lerp(c,bg,1.-exp(-pow(max(t-13.,0.)*.026,2.)));}
 float end=m==0.?99.:t;c+=float3(1.5,.55,.10)*(glow(o,d,-1.,end)+glow(o,d,1.,end));
 return c;}
}

namespace SoyjakScene
{
float frame4(){return wrapped(floor(Now*8.),4.);}
float2 uvBig(float2 p){float2 c=float2(p.x/2.+.5,p.y/2.5);c=clamp(c,.002,.998);return float2((c.x+frame4())/4.,(1.-c.y)/3.);}
float sd(float2 uv,float2 out_){float s=(.502-Cut(uv).a)*.25;return length(out_)>0.?length(out_)+max(s,0.):s;}
float3 A(float3 p){p.xz=spin(p.xz,.62*sin(T*2.*PI));p.x*=1.;return p;}
static const float RN=9.;
float4 runner(float3 p){float a=atan2(p.x,p.z),k=2.*PI/RN,s=a/k-Now/4.5;float id=floor(s+.5);float b=(id+Now/4.5)*k;float3 q=float3(cos(b)*p.x-sin(b)*p.z,p.y,sin(b)*p.x+cos(b)*p.z-1.62);return float4(q,wrapped(id+RN,RN));}
float2 uvRun(float3 q,float id){float f=wrapped(floor(Now*24.)+floor(id*4.7),14.);float2 c=clamp(float2(q.x/.50+.5,(q.y+.01)/.78),.004,.996);return float2((c.x+wrapped(f,7.))/7.*.7,(4.+floor(f/7.)+1.-c.y)/6.);}
float2 map(float3 p){
 float2 r=float2(p.y,9.);float3 q=A(p);
 float2 o=max(abs(q.xy-float2(0,1.25))-float2(1.,1.25),0.);
 float bb=max(length(o),abs(q.z)-.6);
 if(bb>.3)r=un(r,float2(bb-.1,1.));else{
  float2 uv=uvBig(q.xy);r=un(r,float2(ext(sd(uv,o),q.z,.17,.035),1.));
  r=un(r,float2(ext(sd(uv+float2(0,1./3.),o),q.z-.34,.075,.035),2.));
  r=un(r,float2(max(length(q.xy-float2(-.17,.80))-.09,abs(q.z-.2)-.1),2.));}
 float rr=abs(length(p.xz)-1.62);if(rr>.35||p.y>1.)r=un(r,float2(max(rr-.2,p.y-.9),3.));else{
  float4 u=runner(p);float2 oo=max(abs(u.xy-float2(0,.39))-float2(.25,.39),0.);r=un(r,float2(ext(sd(uvRun(u.xyz,u.w),oo)*.78,u.z,.035,.012),3.));}
 return r;}
float3 nor(float3 p){float2 k=float2(1,-1)*.0025;return normalize(k.xyy*map(p+k.xyy).x+k.yyx*map(p+k.yyx).x+k.yxy*map(p+k.yxy).x+k.xxx*map(p+k.xxx).x);}
float sh(float3 o,float3 d){float t=.03,s=1.;[loop] for(int i=0;i<60;i++){float h=map(o+d*t).x;s=min(s,9.*h/t);t+=clamp(h*.8,.015,.3);if(s<.005||t>6.)break;}return smoothstep(0.,1.,s);}
float ao(float3 p,float3 n){float a=0.,k=1.;[loop] for(int i=1;i<5;i++){float h=.06*float(i);a+=(h-map(p+n*h).x)*k;k*=.7;}return clamp(1.-1.4*a,0.,1.);}
float3 rays(float a){float s=frac(a/(2.*PI)*18.+Now/4.5);return lerp(float3(1.,.67,.0),((float3)(.95)),smoothstep(.0,.02,abs(s-.5)-.17));}
float3 shade(float2 u){
 float3 o=float3(0,2.1,6.4),w=normalize(float3(0,1.02,0)-o),a=normalize(cross(w,float3(0,1,0))),b=cross(a,w),d=normalize(u.x*a+u.y*b+1.78*w);
 float t=2.5,m=0.;[loop] for(int i=0;i<170;i++){float2 h=map(o+d*t);if(h.x<.0009*t){m=h.y;break;}t+=h.x*.8;if(t>16.)break;}
 float3 wall=rays(atan2(u.y-.02,u.x));
 if(m==0.)return wall;
 Far=t;float3 p=o+d*t,n=nor(p),L=normalize(float3(-.55,.95,.75)),alb=((float3)(.95));float sp=.5;
 if(m>8.){alb=rays(atan2(p.x,p.z))*(.95+.1*Stone(p.xz*.4));sp=0.;}
 else if(m<2.5){float3 q=A(p);float f=abs(normalize(A(n)).z);float2 uv=uvBig(q.xy);
  if(m<1.5){alb=f>.75?pow(Cut(uv).rgb,((float3)(2.2))):float3(.80,.36,.30);}
  else {alb=f>.75?pow(Cut(uv+float2(0,1./3.)).rgb,((float3)(2.2))):float3(.42,.68,.50);sp=1.;}
  if(m<1.5&&(q.z<0.))alb=f>.75?float3(.93,.70,.66):alb;}
 else {float4 q=runner(p);float b=atan2(p.x-0.,p.z);float3 nr=n;float f=abs(dot(n,normalize(float3(p.x,0,p.z))));alb=f>.6?pow(Cut(uvRun(q.xyz,q.w)).rgb,((float3)(2.2))):((float3)(.02));}
 float s=sh(p+n*.01,L),nl=max(dot(n,L),0.);float3 h=normalize(L-d);
 float3 c=alb*(nl*s*float3(1.05,1.0,.94)+ao(p,n)*float3(.40,.42,.46))+sp*.35*pow(max(dot(n,h),0.),60.)*s;
 if(m>8.)c=lerp(c*1.05,wall,smoothstep(3.0,5.5,length(p.xz)));
 return c;}
}

namespace BoomerScene
{
// A cookout in a big back yard: the software box from 1995 in the middle, boomers at their grills around it, and four more on
// mowers going round. The circle they mow is short; the grass outside it stands tall
static const float MN=4.,MR=3.05,MS=.0021,SS=.0021;                       // mowers, their circle, and the size of one point of the pictures
static const float3 BX=float3(.96,1.2,.26);                                // half the box
static const float CUT=3.70,TALL=.66;                                      // where the tall grass starts, and how tall
float turn(){return Now*.4;}
float2 cell(float2 q,float2 at,float2 size){float2 c=clamp(q,1.5,size-1.5);return (at+c)/float2(2048.,840.);}
float flat2(float2 q,float2 at,float2 size,float s){float2 o=max(max(-q,q-size),0.);return ((.502-Cut(cell(q,at,size)).a)*76.+length(o))*s;}
float box(float3 p,float3 b){float3 q=abs(p)-b;return length(max(q,0.))+min(max(q.x,max(q.y,q.z)),0.);}
float3 B(float3 p){p.y-=BX.y+.03;p.xz=spin(p.xz,turn());return p;}
// one mower: along its way, up, and out from the middle; the fourth is which one
float4 mow(float3 p){float a=atan2(p.x,p.z),k=2.*PI/MN,go=Now*.40/k;float id=floor(a/k-go+.5),b=(id+go)*k;return float4(cos(b)*p.x-sin(b)*p.z,p.y,sin(b)*p.x+cos(b)*p.z-MR,wrapped(id+MN,MN));}
float2 qm(float4 u){return float2(u.x/MS+360.,828.-(u.y-.012*abs(sin(Now*17.+u.w*2.)))/MS);}
// three boomers on each side, and which one is nearest
float3 at1(float3 p,int i){float s=p.x<0.?-1.:1.;float3 c=i==0?float3(1.72,0,1.02+.10*s):i==1?float3(2.18,0,-.42-.16*s):float3(1.42-.1*s,0,-1.62);
 float3 q=float3(p.x*s,p.yz)-c;q.xz=spin(q.xz,i==0?.30:i==1?.12:-.05);q.x=-q.x;q.y-=.018*abs(sin(Now*2.6+float(i)*1.7+s));return q;}
float2 qs(float3 q){return float2(q.x/SS+240.,828.-q.y/SS);}
float man(float3 q){float bb=max(max(abs(q.x)-.52,abs(q.z)-.1),q.y-1.8);return bb>.25?bb-.04:ext(flat2(qs(q),float2(720,0),float2(480,840),SS),q.z,.05,.02);}
float3 G(float3 p){float s=p.x<0.?-1.:1.;return float3(p.x*s-1.02,p.y,p.z-1.62-.08*s);}
float2 grill(float3 p){float3 q=G(p);float bb=box(q-float3(0,.45,0),float3(.40,.48,.40));if(bb>.2)return float2(bb,4.);
 float r=length(q-float3(0,.66,0));float2 h=float2(max(abs(r-.31)-.018,q.y-.66),4.);
 h=un(h,float2(max(length(q.xz)-.325,abs(q.y-.67)-.012),5.));
 float3 l=float3(abs(q.x),q.y,abs(q.z));float2 e=l.xz-lerp(.24,.13,clamp(q.y/.45,0.,1.));h=un(h,float2(max(length(e)-.018,q.y-.46),6.));
 float3 m=q-float3(clamp(round(q.x/.17),-1.,1.)*.17,.71,clamp(round(q.z/.17),-1.,1.)*.17);h=un(h,float2(length(m*float3(1,2.2,1))*.5-.034,7.));
 return h;}
float blade(float2 p){float2 f=floor(p),u=frac(p);u=u*u*(3.-2.*u);return lerp(lerp(h1(f),h1(f+float2(1,0)),u.x),lerp(h1(f+float2(0,1)),h1(f+float2(1,1)),u.x),u.y);}
float grass(float2 p){float r=length(p)+.10*(blade(p*5.)-.5);if(r<CUT-.02)return 0.;
 float2 w=p+.03*sin(Now*1.6+p.yx*2.3);return smoothstep(CUT,CUT+.10,r)*TALL*(.45+.40*blade(w*17.)+.35*blade(w*41.));}
float2 map(float3 p){
 float r0=length(p.xz);
 float2 r=float2(p.y,9.);if(r0>CUT-.35){float g=p.y-TALL*1.25;r.x=g>.12?g:min((p.y-grass(p.xz))*.42,max(CUT+.03-r0,p.y)+.05);r.x=g>.12?g:(p.y-grass(p.xz))*.42;}
 float far=p.y-2.5;
 if(r0<2.95){r=un(r,float2(box(B(p),BX-.012)-.012,1.));
  [unroll] for(int i=0;i<3;i++)r=un(r,float2(man(at1(p,i)),2.));
  r=un(r,grill(p));
  float3 c=p-float3(0,.17,1.98);r=un(r,float2(box(c,float3(.27,.13,.15))-.02,8.));r=un(r,float2(box(c-float3(0,.18,0),float3(.28,.025,.16))-.02,8.5));
 }else r=un(r,float2(max(r0-2.72,.12),2.));
 float ring=abs(r0-MR);
 if(ring>.5||p.y>1.6)r=un(r,float2(max(max(ring-.36,p.y-1.4),.06),3.));
 else{float4 u=mow(p);r=un(r,float2(ext(flat2(qm(u),((float2)(0.)),float2(720,840),MS)*.85,u.z,.13,.025),3.));}
 return r;}
float3 nor(float3 p){float2 k=float2(1,-1)*.0022;return normalize(k.xyy*map(p+k.xyy).x+k.yyx*map(p+k.yyx).x+k.yxy*map(p+k.yxy).x+k.xxx*map(p+k.xxx).x);}
float sh(float3 o,float3 d){float t=.03,s=1.;[loop] for(int i=0;i<54;i++){float h=map(o+d*t).x;s=min(s,11.*h/t);t+=clamp(h*.85,.02,.35);if(s<.005||t>6.)break;}return smoothstep(0.,1.,s);}
float ao(float3 p,float3 n){float a=0.,k=1.;[loop] for(int i=1;i<5;i++){float h=.06*float(i);a+=(h-map(p+n*h).x)*k;k*=.7;}return clamp(1.-1.3*a,0.,1.);}
float cloud(float2 p){float v=0.,a=.5;[loop] for(int i=0;i<5;i++){v+=a*blade(p);p=p*2.03+7.;a*=.5;}return v;}
// what is behind the lawn: sky, trees, the house and the fence, each on a plane of its own
float3 yard(float3 o,float3 d){
 float y=max(d.y+.30,0.);float3 c=lerp(float3(.55,.76,.95),float3(.13,.38,.78),clamp(y*2.4,0.,1.));c=lerp(c,((float3)(.97)),smoothstep(.45,.72,cloud(float2(d.x*3.4+Now*.015,y*8.+3.)))*.9);
 float2 q=(o+d*((-15.-o.z)/d.z)).xy;float tree=2.75+.8*sin(q.x*.55+1.)+.5*sin(q.x*1.7)+1.2*(cloud(q*1.3)-.5);if(q.y<tree)c=lerp(float3(.06,.20,.05),float3(.20,.42,.12),cloud(q*2.6))*(.7+.35*q.y/tree);
 q=(o+d*((-12.-o.z)/d.z)).xy-float2(-4.4,0);float roof=4.55-.62*abs(q.x);
 if(abs(q.x)<2.9&&q.y<min(roof,9.)){c=float3(.86,.83,.74)*(.93+.07*step(.12,frac(q.y*4.)));if(roof-q.y<.16)c=float3(.97,.97,.95);
  float2 v=abs(float2(abs(q.x)-1.2,q.y-2.15));if(v.x<.55&&v.y<.55)c=v.x>.47||v.y>.47||v.x<.035||v.y<.035?float3(.98,.98,.96):float3(.30,.45,.60)+.2*(q.y-1.8);}
 else if(abs(q.x)<3.25&&q.y<roof+.24&&q.y>roof-.1)c=float3(.36,.17,.13);
 q=(o+d*((-8.6-o.z)/d.z)).xy;float k=q.x/.36,id=floor(k),f=frac(k),top=1.72-.10*abs(f-.5)*2.;
 if(q.y<top){float g=blade(float2(q.x*30.,q.y*2.)+id*9.);c=float3(.62,.40,.22)*(.72+.25*h1(float2(id,3.))+.22*g)*(abs(f-.5)>.455?.35:1.);if(abs(q.y-1.3)<.07||abs(q.y-.45)<.07)c*=.86;}
 return c;}
float3 lawn(float3 p){float g=Stone(p.xz*.9)*.6+blade(p.xz*46.)*.5;float3 c=float3(.17,.46,.07)*(.55+.75*g);return c*lerp(.80,1.18,smoothstep(-.15,.15,sin((length(p.xz)-MR)*PI/.62+PI*.5)));}
float near2(float3 o,float3 d,float3 c,out float t){t=dot(c-o,d);return length(o+d*t-c);}
float3 shade(float2 u){
 float3 o=float3(0,4.15,9.3),w=normalize(float3(0,.86,0)-o),a=normalize(cross(w,float3(0,1,0))),b=cross(a,w),d=normalize(u.x*a+u.y*b+1.74*w);
 float t=3.2,m=0.;[loop] for(int i=0;i<230;i++){float3 p=o+d*t;if(p.z<-8.6||t>24.)break;float2 h=map(p);if(h.x<.0008*t){m=h.y;break;}t+=h.x*.85;}
 float3 c;float s=1.;
 if(m==0.){c=yard(o,d);t=30.;}
 else{
 Far=t;float3 p=o+d*t,n=nor(p),L=normalize(float3(-.55,1.05,.8)),alb=((float3)(.5)),em=((float3)(0.));float sp=.1;
 if(m>8.8){if(length(p.xz)>CUT-.05&&p.y>.02){float h=p.y/TALL;alb=lerp(float3(.015,.07,.01),float3(.27,.47,.07),clamp(h*.95,0.,1.))*(.75+.5*blade(p.xz*33.));n=normalize(lerp(n,float3(0,1,0),.72));}else{n=float3(0,1,0);alb=lawn(p);}sp=0.;}
 else if(m<1.5){float3 q=B(p),e=B(p+n)-q;sp=.7;float2 v=(float2(q.x*sign(e.z),-q.y)/BX.xy*.5+.5);
  if(abs(e.z)>.6)alb=pow(abs(Cut((float2(1210,0)+clamp(v,.004,.996)*float2(560,700))/float2(2048,840)).rgb),((float3)(2.2)));
  else if(abs(e.x)>.6)alb=pow(abs(Cut((float2(1780,0)+clamp(float2(-q.z*sign(e.x)/BX.z,-q.y/BX.y)*.5+.5,.01,.99)*float2(160,700))/float2(2048,840)).rgb),((float3)(2.2)));
  else alb=float3(.30,.52,.80);}
 else if(m<2.5){float3 q=at1(p,0),e=at1(p+n,0);float d0=abs(man(q));[unroll] for(int i=1;i<3;i++){float3 g=at1(p,i);float dd=abs(man(g));if(dd<d0){d0=dd;q=g;e=at1(p+n,i);}}
  alb=abs((e-q).z)>.6?pow(abs(Cut(cell(qs(q),float2(720,0),float2(480,840))).rgb),((float3)(2.2))):((float3)(.02));}
 else if(m<3.5){float4 q=mow(p);float f=abs(dot(n.xz,normalize(p.xz)));alb=pow(abs(Cut(cell(qm(q),((float2)(0.)),float2(720,840))).rgb),((float3)(2.2)));if(f<.6)alb=alb*.55+.012;sp=.25;}
 else if(m<4.5){alb=float3(.03,.032,.036);sp=1.2;}
 else if(m<5.5){float3 q=G(p);float bar=smoothstep(.25,.35,abs(frac(q.x*18.)-.5));float hot=.6+.4*sin(Now*7.+q.x*20.+q.z*13.);alb=((float3)(.12))*(1.-bar);em=float3(1.,.28,.03)*bar*hot;}
 else if(m<6.5){alb=((float3)(.45));sp=1.;}
 else if(m<7.5)alb=float3(.20,.075,.03);
 else alb=m<8.2?float3(.75,.04,.05):((float3)(.9));
 s=sh(p+n*.012,L);float nl=max(dot(n,L),0.);float3 h=normalize(L-d);
 c=alb*(nl*s*float3(1.15,1.06,.92)+ao(p,n)*float3(.38,.44,.52))+sp*.4*pow(max(dot(n,h),0.),50.)*s+em;
 if(m>8.8)c=lerp(c,float3(.45,.62,.42),smoothstep(9.,22.,t)*.55);
 }
 // flames and smoke over the grills
 [unroll] for(int j=0;j<2;j++){float z=j==0?-1.:1.;float3 g=float3(1.02*z,.74,1.62+.08*z);float tt;
  [unroll] for(int i=0;i<3;i++){float r=near2(o,d,g+float3(.13*(i-1),.07+.05*abs(sin(Now*9.+i*2.+z)),.02*sin(Now*11.+i)),tt);if(tt<t+.1)c+=float3(1.,.42,.06)*.75*exp(-r*r*330.);}
  [unroll] for(int k=0;k<6;k++){float f=frac(Now*.16+k/6.+z*.13);float3 e=g+float3(.16*sin(f*7.+z*2.)+.42*f,.25+1.7*f,-.25*f);float r=near2(o,d,e,tt),v=.10+.26*f;if(tt<t)c=lerp(c,((float3)(.88)),.36*(1.-f)*smoothstep(0.,.15,f)*exp(-r*r/(v*v)));}}
 // the string of party lights
 float3 bulbs[4]={float3(1.,.25,.2),float3(1.,.85,.25),float3(.3,1.,.45),float3(.35,.65,1.)};
 [loop] for(int l=0;l<16;l++){float f=(l+.5)/16.,sag=abs(frac(f*2.)-.5)*2.;float3 e=float3(-3.9+7.8*f,2.35+.55*sag*sag,-3.1);float tt,r=near2(o,d,e,tt);if(tt<t){float3 k=bulbs[l%4];float on=.65+.35*sin(Now*3.+l*2.1);c=lerp(c,k*1.05,smoothstep(.085,.06,r));c+=k*.30*on*exp(-r*r*32.);}}
 {float2 q=(o+d*((-3.1-o.z)/d.z)).xy;float tt=(-3.1-o.z)/d.z;if(tt<t&&abs(q.x)<3.95){float sag=abs(frac((q.x+3.9)/7.8*2.)-.5)*2.;c=lerp(c,((float3)(.05)),smoothstep(.022,.010,abs(q.y-(2.44+.55*sag*sag))));if((abs(abs(q.x)-3.9)<.035||abs(q.x)<.035)&&q.y<3.0)c=float3(.30,.20,.12);}}
 return c;}
}

float4 Finish(float3 c)
{
    // The colours above are what should be on screen, so undo what PresentPS does to the light
    c = clamp(c, 0, 0.985);
    float3 a = 2.43 * c - 2.51, b = 0.59 * c - 0.03;
    c = (-b - sqrt(max(b * b - 0.56 * a * c, 0))) / (2 * a) / 1.15;
    return float4(c * Weight, Weight);
}
float2 Start(float4 pos, float turn)
{
    Now = Time;
    T = frac(Time / turn);
    uint h = (uint)pos.x * 1973u + (uint)pos.y * 9277u + PassNo * 26699u + FrameNo * 81173u;
    h = (h ^ (h >> 15)) * 2246822519u; h = (h ^ (h >> 13)) * 3266489917u; h ^= h >> 16;
    return (pos.xy + float2(h & 0xffffu, h >> 16) / 65536.0 - 0.5 - Res * 0.5) / Res * float2(1, -1);
}
float4 PepePS(float4 pos : SV_Position) : SV_Target { float2 u = Start(pos, 10); return Finish(PepeScene::shade(u)); }
float4 SoyjakPS(float4 pos : SV_Position) : SV_Target { float2 u = Start(pos, 6); return Finish(SoyjakScene::shade(u)); }
float4 BoomerPS(float4 pos : SV_Position) : SV_Target { float2 u = Start(pos, 10); return Finish(BoomerScene::shade(u)); }

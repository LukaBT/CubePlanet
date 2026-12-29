layout(location=0)in ivec4 aPi;layout(location=1)in uvec2 aSU;layout(location=2)in vec4 aNn;layout(location=3)in uvec4 aMf;
// (the planet's water has no lamp light of its own: there vBl is how deep it is at the corner, m, 15 and more: 1)
uniform mat4 uVP;uniform vec3 uO,uC,uWdir;uniform float uWt,uWnd,uTime;out vec2 vUv;flat out float vL;out float vS,vO;out vec3 vN;out vec3 vP;out float vAO,vBl;flat out uint vF;flat out vec4 vFl;out vec3 vUpV,vLoc;
// uK: a rotation quaternion for vessel sections (kept in the vessel's frame: MovingParts.PrepareVessels), zero (no turn) for the rest
vec3 qTurn(vec3 v){vec3 t=2.*cross(uK.xyz,v);return v+uK.w*t+cross(uK.xyz,t);}
void main(){vec3 aP=qTurn(vec3(aPi.xyz)*.00390625),aN=qTurn(aNn.xyz);float aL=float(aPi.w),aS=float(aSU.x&4095u)*(1./120.);vBl=float(aSU.x>>12)*(1./15.);vec2 aUv=vec2(float(aSU.y&31u),float((aSU.y>>5)&31u))*.0625;if(uWt<.5&&(aSU.y&4096u)!=0u)aUv*=16.;/* faces merged (Mesher.Merge): u and v in blocks */
 vAO=float((aSU.y>>10)&3u);uint mf=aMf.w&127u;vF=mf|(aMf.w&128u);if((mf&64u)!=0u){aUv=vec2(float(aSU.y&255u),float(aSU.y>>8))*.00390625;vAO=3.;}vec3 p=aP+uO;float sf=step(1.5,aS),oq=floor(max(aS-2.,0.)*.5)*sf,wh=1.;
 bool vw=uWt>1.15&&uWt<1.35;if(uWt>.5&&uWt<1.5&&sf>.5&&!vw){vec3 wp=p+uC,up=normalize(wp);wh=shoal(vBl*15.);p+=up*waveSum(up).x*(oq*.125*wh);}
 if(uWt<.5&&(mf&4u)!=0u){vec3 wq=p+uC,uq=normalize(wq),sq=normalize(cross(uq,vec3(.31,.83,.47)));float ph=dot(wq,vec3(.7,.4,.6))*.5;p+=(sq*sin(uTime*1.3+ph)+cross(uq,sq)*cos(uTime*1.1+ph*1.3))*.1*aUv.y*aUv.y;}
 if(uWt<.5&&uWnd>.01){float lf=float(mf&1u),pl=float((mf>>1)&1u);
  if(lf+pl>.5){vec3 wp=p+uC;float g=.5+.5*sin(dot(wp,uWdir)*.07-uTime*(1.2+3.*uWnd)),a=uWnd*(lf*.12+pl*.34*aUv.y*aUv.y);
   p+=(uWdir*(.35+.65*g)+cross(normalize(wp),uWdir)*sin(dot(wp,vec3(.9,.7,1.1))*.9+uTime*(3.+5.*uWnd))*.35)*a;}}
 // water flow (Mesher.FlowBits): bits 10..15 = direction (3 bits, 45 degree steps in the t1 / t2 frame) + strength (3 bits)
 vFl=vec4(0.);if(uWt>.5&&uWt<1.5&&!vw){uint fb=(aSU.y>>10)&63u;float fs=float(fb>>3)/7.;if(fs>0.){vec3 uq=normalize(aP+uO+uC),q1=normalize(cross(uq,vec3(.31,.83,.47))),q2=cross(uq,q1);float fa=float(fb&7u)*.7853982;vFl=vec4(q1*cos(fa)+q2*sin(fa),fs);}}
 // a vessel's water (uWt 1.25): its point in the vessel's frame (the section's corner uVO.xyz), its up there: in a ring's band (uVO.w) toward
 // the axis through uVA.xy (along the vessel's z), else the vessel's y; turned to the world like the section
 vUpV=vec3(0.);vLoc=vec3(0.);if(vw){vec3 loc=vec3(aPi.xyz)*.00390625+uVO.xyz;vec2 ax=uVA.xy-loc.xy;vUpV=qTurn(uVO.w>.5&&dot(ax,ax)>1e-6?vec3(normalize(ax),0.):vec3(0.,1.,0.));vLoc=loc;}
 // a vessel's faces (flag 128, VesselLight): their up inside it the same way (a section's push); things drawn aboard without one: none
 else if((aMf.w&128u)!=0u&&dot(uK,uK)>.5){vec3 loc=vec3(aPi.xyz)*.00390625+uVO.xyz;vec2 ax=uVA.xy-loc.xy;vUpV=qTurn(uVO.w>.5&&dot(ax,ax)>1e-6?vec3(normalize(ax),0.):vec3(0.,1.,0.));}
 vP=p;gl_Position=uVP*vec4(p,1.);vUv=aUv;vL=aL;
 if(abs(aL-FIRE_FIRST)<.5&&uWt<.5)vL=aL+mod(floor(uTime*11.+dot(vec3(aPi.xyz)*.00390625,vec3(3.7,1.9,5.3)))+8.,8.); /* (the flames: eight pictures, each fire at another of them) */
 vS=aS-2.*sf-2.*oq;vO=oq*.125*wh;vN=aN;}
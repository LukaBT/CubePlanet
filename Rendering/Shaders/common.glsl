
uniform float uWR,uWF,uWC;
uniform vec3 uS,uC,uWind;
uniform float uOvc,uStorm,uFlash,uSnow,uWet;
uniform float uR,uAT,uTime,uFog,uRc0,uRc1,uCov,uShOn,uCsOn;
uniform sampler3D uN;
float gAO=1.; // ambient occlusion of the current fragment (1 = open), set by the terrain shader
float gBl=0.; // block light (lamps) of the current fragment 0..1, set by the terrain shader
// (uAT 0: a world without air, its sunlight white down to the horizon and gone at once behind it)
vec3 sunTint(float se){vec3 w=vec3(1.,.97,.91);return uAT<=0.?w:mix(w,mix(vec3(1.,.36,.1),vec3(1.,.95,.84),smoothstep(0.,.5,se)),uSk[4].w);}
vec3 sunCol(float se){return sunTint(se)*uSk[0].rgb*(uAT<=0.?smoothstep(-.008,.008,se):smoothstep(-.07,.12,se));}
vec3 tmap(vec3 c){c*=.9;c=(c*(2.51*c+.03))/(c*(2.43*c+.59)+.14);return pow(clamp(c,0.,1.),vec3(1./2.2));}
// analytic sky radiance seen along d by a viewer whose local up is 'up' (sun direction s)
vec3 skyCol(vec3 d,vec3 up,vec3 s){
 float mu=dot(d,up),se=dot(s,up),sd=max(dot(d,s),0.);
 float day=smoothstep(-.14,.3,se),tw=1.-smoothstep(0.,.42,abs(se+.03)),k=pow(1.-clamp(mu,0.,1.),2.6);
 float nz=min(uCl[5].z,1.);vec3 zen=mix(mix(vec3(.004,.007,.02),uSk[2].rgb*.008,nz),uSk[1].rgb*uSk[0].rgb,day),hor=mix(mix(vec3(.012,.018,.04),uSk[2].rgb*.02,nz) /* (thick haze has its own colour by night too) */,uSk[2].rgb*uSk[0].rgb,day);
 vec3 c=mix(zen,hor,k);
 c+=tw*k*(uSk[3].rgb*(.2+.8*pow(sd,3.))+vec3(.16,.1,.26)*max(0.,1.-uCl[5].z)*(1.-sd)*.5)*uSk[0].rgb; /* (no violet in thick haze) */
 float dl=smoothstep(-.1,.2,se);
 c+=dl*(pow(sd,18.)*vec3(1.,.8,.55)*.3+pow(sd,300.)*vec3(1.,.9,.75)*1.5)*uSk[0].rgb;
 c*=mix(1.,.7,clamp(-mu*3.,0.,1.));
 c=mix(c,vec3(dot(c,vec3(.3,.5,.2)))*.75,uOvc*.85);c+=uFlash*vec3(.5,.55,.8)*(.3+.7*k);
 if(uCl[5].y>.5)c*=mix(vec3(.60,.46,.26),vec3(.84,.75,.52),smoothstep(mix(uR,uRc1,.4),uRc1,length(uC)));else if(uCl[5].z>0.)c*=1.+.7*min(uCl[5].z,1.)*(1.-uAir); /* (under a closed deck: what light comes through it, more the higher one is) */
 return c;}
vec3 skyFog(vec3 d,vec3 up){vec3 h=d-up*dot(d,up);float l=length(h);h=l>1e-4?h/l:d;return skyCol(normalize(mix(d,h,.75)),up,uS);}
// Heavy air and haze (uCl[5].z: how much of it there is over the ground, its optical depth; w: how high up it is e times thinner): it thins out with height and ends nowhere, so nor does one see it end.
// colm: how much of it lies on a line from r outwards to space, mu: how steeply up (in what lies straight over the ground); round the planet's curve (Chapman's function, as Schueler comes near it)
float colm(float r,float mu){float H=uCl[5].w,X=uR/H,h=max(r-uR,0.)/H,c=sqrt(1.5708*(X+h));if(mu>=0.)return c/((c-1.)*mu+1.)*exp(-h);
 float x=sqrt(max(1.-mu*mu,0.))*(X+h);return 2.*sqrt(1.5708*x)*exp(min(X-x,20.))-c/((1.-c)*mu+1.)*exp(-h);}
// how much of it there is between the eye and wp (its optical depth, over the haze every air has)
float thick(vec3 wp,float dist){if(uCl[5].z<=0.)return 0.;float H=uCl[5].w,a=length(uC),b=length(wp);
 if(dist<3000.){float x=max(a-uR,0.)/H,y=max(b-uR,0.)/H,h=y-x,p=exp(-x),q=exp(-y);return uCl[5].z/H*dist*(abs(h)<.01?.5*(p+q):(p-q)/h);}
 vec3 d=(wp-uC)/dist;float m0=dot(uC,d)/a,m1=dot(wp,d)/b;return uCl[5].z*max(m1<0.?colm(b,-m1)-colm(a,-m0):colm(a,m0)-colm(b,m1),0.);}
// all of it along d, out to space
float thickSky(vec3 d){if(uCl[5].z<=0.)return 0.;float a=length(uC);return uCl[5].z*max(colm(a,dot(uC,d)/a),0.);}
// over which place the haze is lit that one sees along d before what is t far: in thick haze not at its far end but somewhat before it, where most of what one sees of it lies
vec3 hazePt(vec3 d,float t){return normalize(uC+d*max(t-(uCl[5].z>0.?1.7*sqrt(uR*uCl[5].w)*min(uCl[5].z,1.):0.),0.));}
// whose sky colours the haze before a place: its own, or deep under a closed deck, where the light is the same all round, that over the eye
vec3 hazeUp(vec3 up){return uCl[5].y>.5?normalize(mix(normalize(uC),up,smoothstep(uRc0,uRc1,length(uC)))):up;}
// ---- clouds (Clouds.cs says how high, how many, of what; uCloudN: R = Perlin-Worley shapes, GBA = Worley detail) ----
// Three kinds over each other: heaps (cDens), fields of flakes (mDens), veils of ice (vDens). weather = where they may form: two large, non-matching scales so the pattern never visibly repeats; shapes =
// Perlin-Worley limited by a height profile (flat bases, rounded tops, taller where coverage is dense), eroded by Worley detail (wispy at the bottom, billowy at the top).
float cRemap(float v,float l0,float h0,float l1,float h1){return l1+(v-l0)*(h1-l1)/max(h0-l0,1e-4);}
// seen from far (d: how far, m): the noise's smaller copy (mip) that fits a pixel there (about 1.3 mm a metre at this field of view), so the shapes stay, filtered, instead of speckling and missing the cache
float cMip(float d,float per){return max(0.,log2(d*1.3e-3*128./per));}
// what the large weather adds to the cover: systems hundreds of km across (420, 160 and 53 km: a few round the planet, not a grid) and the climate's belts, as on Earth: cloudy at the equator, a clear one
// round 27 degrees (the deserts'), stormy round 55, more of them the faster a planet turns. gCL: set once for a ray that stays within a few km of one place
float gCL=-10.;
// the clouds go round the planet's axis with its winds (uWind: by how much, cos and sin; z: how much of it since the weather's map was made): where what is at p now was in the noise. uWindW, uWindD: how they
// change by themselves, much more slowly than they go
vec3 cAt(vec3 p){return vec3(p.x*uWind.x-p.z*uWind.y,p.y,p.x*uWind.y+p.z*uWind.x);}
// the weather at a place (Weather.Map): cover, rain, fog or dust, what lies on the ground
vec4 wxAt(vec3 p){vec3 u=normalize(p);return textureLod(uSkyM,vec3(atan(u.x,u.z)/6.2831853+.5-uWind.z,.5-asin(clamp(u.y,-1.,1.))/3.1415927,uWx[0].x),0.);}
float gWet=0.; // (how hard it rains where cLarge was asked last: there the heaps are thick, tall and dark)
float cLarge(vec3 p,float d){if(uWx[0].x>=0.){vec4 w=wxAt(p);gWet=w.g;p=cAt(p);return (w.r*2.-1.)*1.2+(textureLod(uCloudN,p*uCl[5].x*(1./53000.)+uCl[4].yzx+uWindW*.45,cMip(d*uCl[5].x,53000.)).g-.5)*.4;}
 float la=abs(asin(clamp(p.y/length(p),-1.,1.)))*uCl[4].w;p=cAt(p)*uCl[5].x;d*=uCl[5].x;vec3 S=uCl[4].xyz;
 float L=textureLod(uCloudN,p*(1./420000.)+S+uWindW*.057,0.).r*.5+textureLod(uCloudN,p*(1./160000.)+S.zxy+uWindW*.15,cMip(d,160000.)).r*.3+textureLod(uCloudN,p*(1./53000.)+S.yzx+uWindW*.45,cMip(d,53000.)).g*.2;
 float band=.3*exp(-la*la/.0225)-.45*exp(-(la-.47)*(la-.47)/.0225)+.25*exp(-(la-.95)*(la-.95)/.04);return (L-.5)*2.6+band-.12;}
// how much cloud there may be at a place, and (gOff) how far over the lowest of them those there begin, as a share of the layer: not all at one height
float gOff=0.;
float cW(vec3 p,float d){vec3 S=uCl[4].xyz,q=cAt(p);vec4 A=textureLod(uCloudN,q*(1./24000.)+S+uWindW,cMip(d,24000.));float b=textureLod(uCloudN,q*(1./9700.)+S.zxy+uWindW*2.47,cMip(d,9700.)).g;
 gOff=.42*smoothstep(.3,.7,A.g)*(1.-.75*uCl[5].y)*(1.-.8*gWet);return clamp((A.r*.7+b*.5-.62)*2.4+uCov*1.1+(gCL>-9.?gCL:cLarge(p,d)),0.,1.);}
float cDens(vec3 p,float h,bool lite){
 float wc=cW(p,0.);if(wc<.01)return 0.;
 float t=(h-gOff)/(mix(.58,.97,gWet)*(.35+.65*wc));if(t<=0.||t>=1.)return 0.;
 float prof=smoothstep(0.,.1,t)*(1.-smoothstep(.5,1.,t)),z=uCl[0].y;p=cAt(p);float sh=cRemap(textureLod(uCloudN,p/z+uCl[4].yzx,0.).r*prof,1.-wc,1.,0.,1.);
 if(sh<=0.||lite)return smoothstep(0.,.3,sh);
 vec3 dt=textureLod(uCloudN,p/(z*.18)+uWindD,0.).gba;float det=dt.x*.625+dt.y*.25+dt.z*.125;
 return smoothstep(0.,.3,cRemap(sh,mix(1.-det,det,clamp(t*3.,0.,1.))*.5,1.,0.,1.));} // steep ramp = crisp edges
// the same looked at once, through their fullest height: far off, from orbit, and for their shadows
float cDensL(vec3 p,float d){float wc=cW(p,d);if(wc<.01)return 0.;return smoothstep(0.,.3,cRemap(textureLod(uCloudN,cAt(p)/uCl[0].y+uCl[4].yzx,cMip(d,uCl[0].y)).r,1.-wc,1.,0.,1.));}
// the same at a height in the layer (h), for what is looked at along it
float cDensH(vec3 p,float h,float d){float wc=cW(p,d);if(wc<.01)return 0.;float t=(h-gOff)/(mix(.58,.97,gWet)*(.35+.65*wc));if(t<=0.||t>=1.)return 0.;
 return smoothstep(0.,.3,cRemap(textureLod(uCloudN,cAt(p)/uCl[0].y+uCl[4].yzx,cMip(d,uCl[0].y)).r*smoothstep(0.,.1,t)*(1.-smoothstep(.5,1.,t)),1.-wc,1.,0.,1.));}
float cMid(){return uRc0+(uRc1-uRc0)*.35;}
// fields of flakes, each some hundreds of m wide
float mDens(vec3 p,float h,float d){vec3 S=uCl[4].zyx,w=cAt(p);float a=textureLod(uCloudN,w*(1./52000.)+S+uWindW*.6,cMip(d,52000.)).r,b=textureLod(uCloudN,w*(1./19000.)+S.yzx+uWindW*1.6,cMip(d,19000.)).g;
 float m=clamp((a*.75+b*.45-.62)*2.6+uCl[1].z*1.1+.5*(gCL>-9.?gCL:cLarge(p,d)),0.,1.);if(m<.01)return 0.;
 vec4 n=textureLod(uCloudN,w/uCl[1].w+S.xzy+uWindW*4.,cMip(d,uCl[1].w));float k=2.*h-1.;return smoothstep(0.,.45,cRemap((n.g*.75+n.a*.25)*sqrt(max(1.-k*k,0.)),1.-m*.75,1.,0.,1.));}
// veils of ice drawn out along the way the planet turns: the noise in latitude and longitude, whole tiles of it round the planet (no seam)
float vDens(vec3 p,float d){float gl=gCL>-9.?gCL:cLarge(p,d);p=cAt(p);float z=uCl[2].z,la=asin(clamp(p.y/length(p),-1.,1.)),lo=atan(p.x,p.z)/6.2831853,n=max(1.,floor(6.2831853*uR/(z*6.)+.5));vec3 S=uCl[4].yxz;
 float m=clamp((textureLod(uCloudN,p*(1./97000.)+S+uWindW*.3,cMip(d,97000.)).r-.5)*3.+.25+uCl[2].y*1.5+.35*gl,0.,1.);
 vec2 w=(textureLod(uCloudN,p/(z*1.7)+S.zxy,cMip(d,z*1.7)).rg-.5)*.5;vec3 q=vec3(la*uR/z+w.x,lo*n+w.y,S.x+uWindW.y);
 float f=textureLod(uCloudN,q,cMip(d,z)).r*.6+textureLod(uCloudN,vec3(q.x*2.7,q.y*2.,.31),cMip(d,z*.4)).g*.25+textureLod(uCloudN,vec3(q.x*6.1,q.y*3.,.77),cMip(d,z*.17)).g*.15;
 return mix(m*smoothstep(.36,.74,f+m*.1)*smoothstep(.10,.30,cos(la)),1.,clamp((uCl[2].y-.55)*1.6,0.,1.));}
// a closed deck's top: billows, some tens of km down to one across (0 a valley, 1 a crest), and how high it stands in the layer
float dBill(vec3 p,float d){vec3 S=uCl[4].xyz;p=cAt(p);return clamp((textureLod(uCloudN,p*(1./26000.)+S+uWindW*.92,cMip(d,26000.)).r*.45+textureLod(uCloudN,p*(1./7300.)+S.zxy+uWindW*3.3,cMip(d,7300.)).g*.33+textureLod(uCloudN,p*(1./2100.)+S.yzx+uWindW*11.4,cMip(d,2100.)).g*.22-.28)*2.3,0.,1.);}
// the heaps' shadow on the ground: density where the sun's ray crosses the lower part of the layer
float cloudSh(vec3 wp,float dist){if(uCloudOn<.5||uCl[0].z<=0.)return 1.;if(uCl[5].y>.5)return mix(.22,1.,smoothstep(uRc0,uRc1,length(wp))); /* (under a closed deck: even) */ float rm=cMid(),b=dot(wp,uS),c=dot(wp,wp)-rm*rm,h=b*b-c;if(h<0.)return 1.;
 float t=-b+sqrt(h);if(t<0.)return 1.;vec3 q=wp+uS*t;
 if(uCM0.w>0.){vec2 m=vec2(dot(q,uCM0.xyz),dot(q,uCM1.xyz))*uCM0.w;if(max(abs(m.x),abs(m.y))<.99)return textureLod(uCloudS,m*.5+.5,0.).r;}
 return 1.-.8*smoothstep(0.,.35,cDensL(q,dist));}
// direct sun + moon + hemispheric sky ambient + a dim head-torch in caves
// gSE: the sun's height to use instead of its height over the planet at the point (a vessel's outside: eclSE)
float gSE=-9.;
vec3 lightIt(vec3 alb,vec3 n,vec3 up,vec3 wp,float sky,float sh,float dist){
 float se=gSE>-8.?gSE:dot(uS,up),dayF=smoothstep(-.16,.3,se)*uSk[5].w /* (the sun covered: as by night) */,tw=1.-smoothstep(0.,.42,abs(se+.03));
 vec3 dir=sunCol(se)*2.7*max(dot(n,uS),0.)*sh*cloudSh(wp,dist)*(1.-.8*uOvc);
 vec3 ambS=mix(vec3(.05,.07,.15),uSk[4].rgb*uSk[0].rgb,dayF)+(uAT<=0.?vec3(0.):vec3(.3,.13,.06)*tw*.3*uSk[4].w*uSk[0].rgb);
 vec3 ambG=mix(vec3(.03,.035,.06),vec3(.3,.27,.22)*uSk[0].rgb,dayF);
 vec3 amb=mix(ambG,ambS,dot(n,up)*.5+.5)*mix(.08,1.,sky)*gAO;dir*=.55+.45*gAO;
 vec3 moon=uSk[8].rgb*max(dot(n,uSk[7].xyz),0.)*smoothstep(-.03,.12,dot(up,uSk[7].xyz))*(1.-dayF)*sky;
 vec3 lamp=vec3(1.,.78,.52)*1.6*gBl*gBl*gAO; // block light (lamps)
 return alb*(dir+amb*(1.-.3*uOvc)+moon+lamp+uFlash*vec3(.9,.95,1.2)*sky);}
// a vessel's outside: the sun up (0.5) unless the planet hides it (in its shadow's cylinder behind it, soft at the edge: -0.3)
float eclSE(vec3 wp){float b=dot(wp,uS);if(b>0.)return .5;float d=length(wp-uS*b);return mix(-.3,.5,smoothstep(uR*.99,uR*1.01,d));}
// inside a vessel's sealed room: no light from outside; a ring's sky (e: how open to it, day: its daylight) lights it from its ceiling
// (up: toward the ring's axis; zero for things drawn aboard without it: lit evenly), and the lamps' block light
vec3 lightRing(vec3 alb,vec3 n,vec3 up,float e,float day){
 float k=e*day,nu=dot(up,up)>.25?dot(n,normalize(up)):.3;
 vec3 dir=vec3(1.,.95,.86)*1.25*max(nu,0.)*k*(.55+.45*gAO);
 vec3 amb=mix(vec3(.24,.22,.19),vec3(.42,.5,.68),nu*.5+.5)*mix(mix(.2,.035,smoothstep(0.,.2,e)),1.,k)*gAO; // (a closed room without a lamp: dim, not black; a ring's hall at night darker)
 vec3 lamp=vec3(1.,.78,.52)*1.6*gBl*gBl*gAO;
 return alb*(dir+amb+lamp);}
// sun shadow: up to 3 cascades (uShN), the nearest one that contains the point; 5x5 PCF in the near cascade, 3x3 further out
float shadowAt(vec3 p,vec3 n){
 if(uShOn<.5)return 1.;float nl=dot(n,uS);if(nl<=0.)return 1.;
 float off=.3+.5*(1.-nl),L=0.;vec4 sc=uLV*vec4(p+n*off,1.);
 if(max(abs(sc.x),abs(sc.y))>.96&&uShN>1.5){L=1.;sc=uLV1*vec4(p+n*off*2.5,1.);
  if(max(abs(sc.x),abs(sc.y))>.96&&uShN>2.5){L=2.;sc=uLV2*vec4(p+n*off*6.,1.);}}
 vec3 q=sc.xyz*.5+.5;if(q.z>=1.||q.z<=0.)return 1.;
 q.z-=.0006+.0016*(1.-nl);float s=0.,ws=0.;
 if(L<.5){for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++){float w=exp(-float(i*i+j*j)*.18);s+=w*texture(uSh,vec4(q.xy+vec2(float(i),float(j))*uShT*1.25,L,q.z));ws+=w;}}
 else{for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++){s+=texture(uSh,vec4(q.xy+vec2(float(i),float(j))*uShT*1.2,L,q.z));ws+=1.;}}
 float last=L>uShN-1.5?1.:0.;
 return mix(s/ws,1.,last*smoothstep(.8,1.,max(abs(sc.x),abs(sc.y))));}
// inverse of tmap(): turns a stored (tone-mapped, gamma) colour back into linear light so reflections blend like the sky term they replace
vec3 itm(vec3 y){y=pow(clamp(y,0.,.995),vec3(2.2));vec3 a=2.51-2.43*y,b=.03-.59*y,c=-.14*y;return (-b+sqrt(b*b-4.*a*c))/(2.*a)/.9;}
// screen-space reflection: march the reflected ray and look it up in the previous frame (colour + view distance), reprojected with last frame's camera
// gVW: a vessel's water: the last frame's picture is searched from the camera now, not where it was (riding a ship in orbit the camera
// moves ~130 m a frame with everything round it: from where it was, the reflections came from the wrong places and flickered)
bool gVW=false;
// gRing: a vessel's water inside its ring's hall or a sealed room, lit as the blocks there by its ring's day (lightRing): its brightness
// (inside light x the day, 0..1); -1 outside, lit by the sun. (By the sun a spinning ring's lake, its surface turning, went light and dark once a turn.)
float gRing=-1.;
vec3 ringSky(){return vec3(.31,.56,.86)*(.04+1.9*gRing);} // the sky panels' glow (terrain.frag) it reflects
vec3 reflCol(vec3 wp,vec3 Rd,vec3 up,float dist){
 vec3 sky=gRing>=0.?ringSky():skyCol(Rd,up,uS);
 if(uSsr<.5||dist>420.)return sky;
 vec3 r0=wp-(gVW?uC:uPC);float t=.35,dt=.5;
 if(uCM1.w>.5){ // longer steps, as far in all; what a step went past is found between its two ends by how deep each lies
  float tp=0.,dp=-1.;
  for(int i=0;i<15;i++){
   vec3 rl=r0+Rd*t;vec4 cp=uPVP*vec4(rl,1.);if(cp.w<=.05)break;
   vec2 uv=cp.xy/cp.w*.5+.5;if(uv.x<0.||uv.y<0.||uv.x>1.||uv.y>1.)break;
   float sd=texture(uHistD,uv).r,pd=length(rl),in1=pd-sd;
   if(in1>.08&&in1<dt*1.1+.6){
    float f=dp<0.?clamp(-dp/max(in1-dp,1e-3),0.,1.):1.;vec3 rh=r0+Rd*mix(tp,t,f);vec4 ch=uPVP*vec4(rh,1.);vec2 u2=ch.xy/ch.w*.5+.5;
    vec2 e=smoothstep(0.,.07,u2)*smoothstep(0.,.07,1.-u2);vec4 h=texture(uHist,u2);
    return mix(sky,itm(h.rgb),e.x*e.y*h.a*(1.-smoothstep(260.,420.,dist))*(1.-smoothstep(.85,1.,float(i)/15.)));}
   tp=t;dp=in1;t+=dt;dt*=1.47;}
  return sky;}
 for(int i=0;i<28;i++){
  vec3 rl=r0+Rd*t;vec4 cp=uPVP*vec4(rl,1.);if(cp.w<=.05)break;
  vec2 uv=cp.xy/cp.w*.5+.5;if(uv.x<0.||uv.y<0.||uv.x>1.||uv.y>1.)break;
  float sd=texture(uHistD,uv).r,pd=length(rl);
  if(pd>sd+.08&&pd<sd+dt*1.6+.6){
   vec2 e=smoothstep(0.,.07,uv)*smoothstep(0.,.07,1.-uv);vec4 h=texture(uHist,uv);
   return mix(sky,itm(h.rgb),e.x*e.y*h.a*(1.-smoothstep(260.,420.,dist))*(1.-smoothstep(.85,1.,float(i)/28.)));}
  t+=dt;dt*=1.2;}
 return sky;}
// (snow and wet from the hours before, where the sky is open)
// near: ground made of blocks, where the snow lies in layers of its own (SnowCover): only once they are deep is what sticks out between them, under grass and bushes, white too
vec3 wxAlb(vec3 a,vec3 n,vec3 up,float sky,bool near){if(uWx[0].y<.5)return a;float s=wxAt(up).a*2.-1.;if(near&&(s>0.||uWx[3].z>0.))s=uWx[3].z;if(abs(s)<.01)return a;float t=smoothstep(.55,.9,dot(n,up))*smoothstep(.5,.9,sky);return s>0.?mix(a,vec3(.8,.85,.9),s*t):a*(1.+.38*s*smoothstep(.5,.9,sky));}
// the water's ripples are found at gNP (the world point; a vessel's water: its point in the vessel's frame) and it is lit with up gLU (the
// planet's, as everything else; a vessel's water keeps its own up for its surface)
vec3 gNP,gLU;
vec3 waterShade(vec3 wp,vec3 V,vec3 n,vec3 up,vec3 alb,float dist,float dep,out float al){
 vec3 ng=n,t1=normalize(cross(up,vec3(.31,.83,.47))),t2=cross(up,t1);vec2 p=vec2(dot(gNP,vec3(.62,.21,-.75)),dot(gNP,vec3(-.35,.9,.27)));
 float T=uWTm,lod=1.-smoothstep(40.,220.,dist),lw=1.-smoothstep(150.,520.,dist),topF=max(dot(ng,up),0.);
 vec4 wvv=vec4(0.);vec3 nw=ng;
 if(lw>0.||lod>0.){ // (beyond 520 m they all fade to nothing: not worked out)
 wvv=waveSum(up)*(1.-gCalm);
 vec2 g=vec2(1.,.3)*(1.7*.6*cos(1.7*dot(vec2(1.,.3),p)+T*1.3))+vec2(-.4,1.)*(2.3*.5*cos(2.3*dot(vec2(-.4,1.),p)-T*1.1))
  +vec2(.8,-.7)*(3.1*.3*cos(3.1*dot(vec2(.8,-.7),p)+T*1.7))+vec2(-.9,-.4)*(4.7*.2*cos(4.7*dot(vec2(-.9,-.4),p)-T*2.1));
 vec3 q=gNP*.09+vec3(T*.011,T*.007,T*.009);float h0=texture(uN,q).r;g+=vec2(texture(uN,q+t1*.02).r-h0,texture(uN,q+t2*.02).r-h0)*17.;
 vec3 q2=gNP*.4+vec3(-T*.03,T*.02,T*.025);float h1=texture(uN,q2).r;g+=vec2(texture(uN,q2+t1*.02).r-h1,texture(uN,q2+t2*.02).r-h1)*10.;
 nw=normalize(ng-wvv.yzw*lw*topF-(t1*g.x+t2*g.y)*.03*lod*uWR*(1.+1.5*uSea)*topF);}
 bool under=dot(-V,ng)<0.;if(under)nw=-nw;
 float cs=max(dot(-V,nw),0.);
 bool rl=gRing>=0.;float se=dot(uS,gLU),dayF=rl?gRing:smoothstep(-.16,.3,se),dd=smoothstep(.04,.9,dep);
 vec3 wc=mix(vec3(.04,.46,.47),vec3(.01,.06,.2),dd);wc=mix(wc,alb*.7,.25);wc*=1.-.4*uStorm;if(uDryN.y>.5)wc=mix(vec3(.16,.085,.03),vec3(.022,.012,.006),dd); // (a sea of methane: dark, brown with what falls into it)
 vec3 body=(rl?lightRing(wc,nw,up,1.,gRing):lightIt(wc,nw,gLU,wp,1.,1.,dist))*.85+wc*.12*dayF*(1.-dd)*(rl?vec3(1.):uSk[0].rgb);
 float foam=0.;
 if(topF>.9&&lod>0.){ // (foam fades out by 220 m)
  foam=smoothstep(.76,.9,texture(uN,gNP*.45+vec3(T*.02,-T*.015,0.)).r)*(1.-smoothstep(.1,.2,dep))*.6;
  float cr=smoothstep(.55,.9,wvv.x/(waveMax()*max(1.-gCalm,.25)))*smoothstep(.4,.7,texture(uN,gNP*.3+vec3(T*.03,0.,T*.02)).r)*.6;
  foam=max(foam,cr)*lod*uWF*(1.+1.2*uSea);
  body=mix(body,lightIt(vec3(.9,.95,1.),nw,gLU,wp,1.,1.,dist),clamp(foam,0.,1.));}
 // flowing water (gFlow): on top faces ripples and foam streaks drift along the flow, faster and whiter the stronger it is;
 // on side faces (a waterfall) white streaks run down
 if(gFlow.w>0.){
  float fs=gFlow.w,fl=1.-smoothstep(70.,260.,dist),ff=0.;vec3 fd=gFlow.xyz;
  if(topF>.5){
   float sp=.4+3.2*fs;vec3 pr=cross(up,fd);
   float ph=fract(T*.3),ph2=fract(T*.3+.5),wgt=abs(ph-.5)*2.;   // two phases of the moving pattern, blended so it never stretches
   vec3 a1=wp*.5-fd*(ph*sp*1.67),a2=wp*.5-fd*(ph2*sp*1.67);
   float h1=texture(uN,a1).r,h2=texture(uN,a2).r;
   vec2 g1=vec2(texture(uN,a1+t1*.03).r-h1,texture(uN,a1+t2*.03).r-h1),g2=vec2(texture(uN,a2+t1*.03).r-h2,texture(uN,a2+t2*.03).r-h2);
   vec2 gg=mix(g1,g2,wgt)*14.;nw=normalize(nw-(t1*gg.x+t2*gg.y)*(.05+.12*fs)*fl);
   float st=texture(uN,fd*(dot(wp,fd)*.12-T*sp*.12)+pr*dot(wp,pr)*.9+vec3(.37,.11,.73)).r;
   ff=smoothstep(.66-.18*fs,.86,st)*(.15+.75*fs);
  }else{
   vec3 pr=normalize(cross(up,ng));float st=texture(uN,vec3(dot(wp,pr)*1.4,dot(wp,up)*.16+T*(.5+1.5*fs),.53)).r;
   ff=smoothstep(.5-.25*fs,.8,st)*(.35+.6*fs);
  }
  ff*=fl;body=mix(body,lightIt(vec3(.92,.96,1.),nw,up,wp,1.,1.,dist),clamp(ff,0.,1.));foam=max(foam,ff);
 }
 if(under){vec3 rf=refract(V,nw,1.333);vec3 od=dot(rf,rf)>.01?normalize(rf):reflect(V,nw);float win=smoothstep(.62,.72,cs);
  al=.9;return mix(body*.45,(rl?ringSky():skyCol(od,gLU,uS))*vec3(.7,.9,1.)*.9,win);}
 float fr=.06+.94*pow(1.-clamp(cs,0.,1.),4.5);
 vec3 R=reflect(V,nw);R-=2.*min(dot(R,up),0.)*up;
 float rs=rl?0.:max(dot(R,uS),0.);vec3 spec=sunCol(se)*(pow(rs,320.)*16.+pow(rs,40.)*.3);
 al=max(mix(.5+.45*dd,.98,fr),clamp(foam,0.,1.));al=clamp(al*uWC,.1,1.);
 return mix(body,reflCol(wp,R,gLU,dist),fr)+spec;}
// glass panes and ice: sky reflection with fresnel, sun glints, frosted veins in ice
vec3 glassIce(vec3 wp,vec3 V,vec3 n,vec3 up,vec4 c,float L,float dist,float sky,out float al){
 float cs=abs(dot(-V,n)),fr=.05+.95*pow(1.-cs,4.);
 vec3 R=reflect(V,n);R-=2.*min(dot(R,up),0.)*up;
 float se=dot(uS,up),rs=max(dot(R,uS),0.),dayF=smoothstep(-.16,.3,se),lodf=1.-smoothstep(80.,300.,dist);
 vec3 sc=sunCol(se),alb=pow(c.rgb,vec3(2.2)),refl=skyCol(R,up,uS)*(.2+.8*sky);
 if(L<10.){
  float nz=texture(uN,wp*.035).r,nv=texture(uN,wp*.11+.3).r;
  float crack=(1.-smoothstep(0.,.03,abs(nv-.5)))*lodf,frost=smoothstep(.55,.8,texture(uN,wp*.5).r)*lodf;
  vec3 base=alb*mix(.8,1.15,nz);base=mix(base,vec3(.9,.95,1.),frost*.45+crack*.5);
  vec3 col=lightIt(base,n,up,wp,sky,1.,dist)+base*(.18+.2*dayF*uSk[0].rgb)*sky;
  col=mix(col,refl,fr*.85)+sc*(pow(rs,90.)*3.+pow(rs,12.)*.12)*(1.-.5*crack);
  al=min(mix(.7,.95,fr)+crack*.15+frost*.08,.98);return col;}
 float fm=smoothstep(.8,1.,c.a);
 vec3 body=lightIt(alb,n,up,wp,sky,1.,dist),col=mix(body,refl,fr*(1.-fm));
 col+=sc*pow(rs,140.)*6.*(1.-fm);
 al=max(c.a,mix(.07,.7,fr));al=mix(al,.95,fm);return col;}

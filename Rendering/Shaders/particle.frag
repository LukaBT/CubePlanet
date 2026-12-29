// the particles (Particles/ParticleDraw.cs): soft shapes out of the noise volume. The colour comes out times its alpha, so smoke covers and light only adds. Over the finished picture: behind what is nearer (uSrc5: how far off the scene is there), soft where it touches it
in vec2 vUv;in vec3 vP;in vec4 vC;flat in vec4 vCol,vFx;flat in vec3 vSun,vAmb,vL,vFog;flat in vec4 vMs;out vec4 o;
float nz(vec3 p){return textureLod(uN,p,0.).r;}
// what glows, from dull red through orange and yellow to white (h: 0 to about 1.2)
vec3 hot(float h){h=max(h,0.);return vec3(smoothstep(0.,.55,h)*2.7,pow(smoothstep(.1,1.2,h),1.9)*1.75,pow(smoothstep(.62,1.45,h),2.2)*1.5);}
void main(){vec2 uv=vC.xy/vC.w*.5+.5;float dist=length(vP),room=textureLod(uSrc5,uv,0.).r-dist;if(room<=0.)discard;
 int look=int(vFx.y+.5);float seed=vFx.z,al=vCol.a,heat=vFx.x,go=vMs.x,r2=dot(vUv,vUv);vec3 S=vec3(seed*7.13,seed*3.71,seed*5.37),lit=vCol.rgb,add=vec3(0.),em=vec3(0.); // lit: its colour in the light; em: what glows within it; add: light it adds
 float soft=clamp(room/max(vFx.w,.01),0.,1.)*clamp((dist-.15)/max(vFx.w*1.5,look==2?1.5:.25),0.,1.);
 if(look==0){ // a puff: a ball whose edge the noise eats into, lit from the sun's side; hot, it glows from inside through its folds
  if(r2>1.)discard;float r=sqrt(r2);vec3 q=vec3(vUv*.21,go*.16)+S;float a=nz(q),b=nz(q*2.3+.37),c=nz(q*5.1+.71),n=a*.5+b*.32+c*.18;
  float body=(1.-r2)*1.35+(n-.62)*1.5;float cov=smoothstep(.0,.7,body)*smoothstep(1.,.62,r);if(cov*al<.003&&heat<=0.)discard;
  vec3 N=normalize(vec3(vUv*1.05,sqrt(max(1.-r2,0.))+.25));vec2 g=vec2(nz(q+vec3(.03,0.,0.))-a,nz(q+vec3(0.,.03,0.))-a);N=normalize(N-vec3(g*2.6,0.));
  float w=clamp(dot(N,vL)*.6+.42,0.,1.),deep=.55+.45*smoothstep(.15,.85,n);
  vec3 light=vSun*w*deep+vAmb*(.62+.38*N.y)*deep;light+=vec3(1.,.42,.12)*vMs.y*(.55-.45*N.y)*1.6; // (a fire under it)
  if(vMs.w<.5)light=vec3(1.);lit*=light;float h=heat*(1.12-.5*r)+(n-.56)*(.35+heat)*1.9;em=hot(h)*smoothstep(0.,.25,heat);al*=cov;
  lit*=1.-.7*clamp(heat*1.4,0.,1.);}
 else if(look==1){ // a tongue of fire: noise that runs up it bends it and tears its top
  float v=vUv.y*.5+.5,run=go*.9;float a=nz(vec3(vUv.x*.09+seed*9.,v*.16-run*.33,seed*4.+run*.05)),b=nz(vec3(vUv.x*.22+seed*5.,v*.33-run*.62,seed*2.7)),x=vUv.x+(a-.5)*1.5*v+(b-.5)*.5*v;
  float wide=.62*pow(max(1.-v,0.),.55)*smoothstep(-.02,.22,v)+.02,k=1.-abs(x)/wide;float body=k*1.15+(b-.5)*.9*v-v*v*.55;float cov=smoothstep(0.,.45,body)*smoothstep(0.,.08,v)*smoothstep(1.,.8,v);if(cov<.004)discard;
  float h=heat*(.42+.75*clamp(body,0.,1.)-.28*v);add=hot(h)*vCol.rgb;lit=vec3(0.);soft=mix(1.,soft,.6);al*=cov;add*=al;al*=.55;}
 else if(look==2){float x=vUv.x,y=vUv.y,k=exp(-x*x*7.)*smoothstep(1.,.3,abs(y))*(.35+.65*smoothstep(-1.,.9,y));if(k<.01)discard;al*=k;add=hot(heat)*1.3*vCol.rgb*al;lit=vec3(0.);al*=.3;}
 else if(look==3){float k=exp(-r2*4.5)-.0111;if(k<=0.)discard;al*=k;add=vCol.rgb*al*(heat>0.?hot(heat):vec3(1.));lit=vec3(0.);al=0.;}
 else if(look==4){float r=sqrt(r2);if(r>1.)discard;float n=nz(vec3(vUv*.2,go*.1)+S);float k=smoothstep(.55,.93,r)*smoothstep(1.,.95,r)*(.7+.6*n);al*=k;lit*=vSun*.7+vAmb+.15;}
 else if(look==5){r2*=1.+.8*(nz(vec3(vUv*.16,go*.3)+S)-.25);if(r2>1.)discard;float z=sqrt(1.-r2);vec3 N=vec3(vUv,z);float w=max(dot(N,vL),0.),rim=1.-z;lit=lit*(vSun*(.25+.5*w)+vAmb*(.8+.5*rim))+vSun*pow(w,24.)*1.6;al*=smoothstep(0.,.35,z)*(.75+.25*rim);}
 else{ // an engine's jet: bright and narrow at the nozzle (below), wider, paler and torn farther on
  float v=vUv.y*.5+.5,a=nz(vec3(vUv.x*.1+seed,v*.35-go*1.7,seed*3.)),wide=mix(.34,.95,sqrt(v)),x=abs(vUv.x)/wide;if(x>1.)discard;float k=(1.-x*x);k*=k;float core=exp(-x*x*9.)*exp(-v*5.);
  float along=smoothstep(0.,.03,v)*pow(1.-v,1.35);al*=k*along*(.72+.56*a);add=(vCol.rgb*2.2+hot(heat)*.8*(1.-v))*al+vec3(1.,.97,.92)*core*2.4*vCol.a*smoothstep(0.,.02,v);lit=vec3(0.);al*=.12;}
 al*=soft;add*=soft;
 if(uCloudOn>.5&&dist>600.){vec4 cl=texture(uSrc3,uv);if(texture(uSrc4,uv).r<dist){al*=1.-cl.a;add*=1.-cl.a;}} // (clouds before it)
 float f=vMs.z;vec3 c=mix(lit,vFog,f)+em*(1.-f);o=vec4(tmap(c)*al+tmap(add*(1.-f)),al);}

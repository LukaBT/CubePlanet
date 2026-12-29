// one particle: a square that faces the camera, or stands along its own way (a flame, a spark, a jet). What light falls on it and what haze lies before it is worked out once for all of it here
layout(location=0)in vec4 aA;layout(location=1)in vec4 aB;layout(location=2)in vec4 aC;layout(location=3)in vec4 aD;layout(location=4)in vec4 aE;
out vec2 vUv;out vec3 vP;out vec4 vC;flat out vec4 vCol,vFx;flat out vec3 vSun,vAmb,vL,vFog;flat out vec4 vMs;
const vec2 Q[6]=vec2[6](vec2(-1.,-1.),vec2(1.,-1.),vec2(1.,1.),vec2(-1.,-1.),vec2(1.,1.),vec2(-1.,1.));
void main(){vec2 q=Q[gl_VertexIndex];vec3 p=aA.xyz;float d=max(length(p),1e-3),s=aA.w;vec3 V=p/d,r,u;
 if(dot(aB.xyz,aB.xyz)>1e-10){float ul=length(aB.xyz);vec3 w=aB.xyz/ul;r=cross(V,w);float l=length(r);r=l>.02?r/l:uRt; // (looked at along it: a round spot, never thinner than it is wide)
  vec3 f=cross(r,V);u=aB.xyz+f*max(0.,s-l*ul);r*=s;}
 else{float a=aB.w,c=cos(a),n=sin(a);vec3 R=normalize(cross(V,uUp)),U=cross(R,V);r=(R*c+U*n)*s;u=(U*c-R*n)*s;}
 vec3 wpos=p+r*q.x+u*q.y;vP=wpos;vUv=q;vC=uVP*vec4(wpos,1.);gl_Position=vC;vCol=aC;vFx=aD;
 vec3 wp=p+uC,up=normalize(wp);float se=dot(uS,up),sky=aE.z;if(uAT<=0.||uAir<.02)se=eclSE(wp);
 float dayF=smoothstep(-.16,.3,se)*uSk[5].w,tw=1.-smoothstep(0.,.42,abs(se+.03));vSun=sunCol(se)*2.1*sky*(1.-.8*uOvc)*(1.+.9*pow(max(dot(V,uS),0.),6.)); // (toward the sun it shines through)
 vec3 amb=mix(vec3(.045,.055,.1),uSk[4].rgb*uSk[0].rgb,dayF)+(uAT<=0.?vec3(0.):vec3(.3,.13,.06)*tw*.3*uSk[4].w*uSk[0].rgb),moon=uSk[8].rgb*smoothstep(-.03,.12,dot(up,uSk[7].xyz))*(1.-dayF)*.6;
 vAmb=amb*mix(.35,1.,sky)*(1.-.3*uOvc)+moon*sky+uFlash*vec3(.9,.95,1.2)*sky;if(uAir<.02)vAmb*=.35;
 float f=1.-exp(-d*uFog-thick(wp,d));vFog=skyFog(V,hazeUp(up));vL=vec3(dot(uS,normalize(r)),dot(uS,normalize(u)),-dot(uS,V));
 vMs=vec4(aE.x,aE.y,f,aE.w);}

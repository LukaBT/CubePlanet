out vec4 o;
void main(){vec3 d=viewRay();float r=length(uC),alt=r-uR,w=1.-smoothstep(.001,.1,uAir),R0=uCl[5].y>.5?mix(uRc0,uRc1,.75):uR;if(w<=0.||r<R0)discard; // (R0: the planet's edge as one sees it: a closed deck's top; from under that there is no rim)
 float tc=max(-dot(uC,d),0.);vec3 P=uC+d*tc;float b=length(P),x=(b-R0)/(uAT-R0+uR);if(x>1.)discard;
 float g=x>=0.?pow(1.-x,6.):exp(x*20.);float nd=dot(P/b,uS),lit=smoothstep(-.35,.4,nd),tw=1.-smoothstep(0.,.5,abs(nd));
 o=vec4(mix(uSk[6].rgb,uSk[3].rgb*vec3(.91,1.12,1.5),tw*.8)*uSk[0].rgb*lit*g*w*uSk[6].w*(uCl[5].y>.5?.4:1.1),1.);}
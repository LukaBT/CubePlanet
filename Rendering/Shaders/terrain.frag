in vec2 vUv;flat in float vL;in float vS,vO;in vec3 vN;in vec3 vP;in float vAO,vBl;flat in uint vF;flat in vec4 vFl;in vec3 vUpV,vLoc;
out vec4 o;layout(location=1) out float oD;
// a vessel afloat's dry cells (a hull's inside, a boat's hold): the planet's water there is not drawn (Buoyancy.Masks)
bool dryAt(vec3 p){for(int i=0;i<4;i++){if(float(i)>=uDryN.x)break;vec4 a=uDryM[i*5],b=uDryM[i*5+1],c=uDryM[i*5+2],e=uDryM[i*5+3],s=uDryM[i*5+4];
 vec3 l=vec3(dot(a.xyz,p)+a.w,dot(b.xyz,p)+b.w,dot(c.xyz,p)+c.w)-e.xyz;ivec3 q=ivec3(floor(l)),S=ivec3(s.xyz);
 if(any(lessThan(q,ivec3(0)))||any(greaterThanEqual(q,S)))continue;int k=int(e.w)+q.x+S.x*(q.y+S.y*q.z);
 if(((uDryB[k>>7][(k>>5)&3]>>uint(k&31))&1u)!=0u)return true;}return false;}
void main(){if(uWt>.5&&uWt<1.5&&!(uWt>1.15&&uWt<1.35)&&uDryN.x>.5&&dryAt(vP))discard;gFlow=vFl;vec4 c=(vF&64u)!=0u?texture(uE,vec3(vUv,vL)):texture(uT,vec3(vUv,vL));if(uWt<.5&&c.a<.5)discard;
 vec3 alb=pow(c.rgb,vec3(2.2)),n=normalize(vN),wp=vP+uC,up=normalize(wp),col;float dist=length(vP),al=1.;vec3 V=vP/dist;bool ves=uWt<.5&&(vF&128u)!=0u;if(uWt<.5&&!ves)alb=wxAlb(alb,n,up,vS,true);
 gCalm=1.-vO;if(uWt>1.5)col=glassIce(wp,V,n,up,c,(vF&32u)!=0u?0.:20.,dist,vS,al);else if(uWt>.5){bool vw=uWt>1.15&&uWt<1.35,vin=vw&&vS>.99;gLU=up;gNP=vw?vLoc:wp;gVW=vw;if(vin){gRing=clamp((vS-1.)/.45,0.,1.)*uVA.z;gBl=vBl;}col=waterShade(wp,V,n,vw?normalize(vUpV):up,alb,dist,vin?1./3.:vS,al);}else{float a=vAO/3.;gAO=mix(.38,1.,a*a*(3.-2.*a));gBl=vBl;
  // a vessel (VesselLight): inside a sealed room its own light (its ring's sky's faces glow with its day); outside the real sun, hidden by the planet
  if(ves&&vS>.99)col=abs(vS-1.475)<.004?alb*(.04+1.9*uVA.z)+alb*vBl*vBl:lightRing(alb,n,vUpV,clamp((vS-1.)/.45,0.,1.),uVA.z);
  else{if(ves)gSE=eclSE(wp);col=lightIt(alb,n,up,wp,vS,min(shadowAt(vP,n),smoothstep(.55,.95,vS))*(ves?smoothstep(-.3,.5,gSE):1.),dist);}}
 col=mix(col,skyFog(V,hazeUp(uCl[5].z>0.?hazePt(V,dist):up)),(1.-exp(-dist*uFog-thick(wp,dist)))*mix(.1,1.,(uWt>.5&&uWt<1.5)?1.:min(vS,1.)));o=vec4(tmap(col),al);oD=dist;
 if(uWt<.5&&(vF&8u)!=0u)o.rgb+=c.rgb*c.rgb*1.3*exp(-dist*uFog)*(ves&&abs(vS-1.475)<.004?uVA.z:1.);} // (a ring's sun strips with its day) // emissive blocks (lava, magma, sea lanterns) glow, picked up by bloom
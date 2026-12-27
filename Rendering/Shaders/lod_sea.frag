in float vI;in vec3 vQ;uniform float uNear;out vec4 o;
void main(){if(length(vQ)<uNear)discard;vec3 wp=vQ+uC,up=normalize(wp);float dist=length(vQ),al;vec3 V=vQ/dist;
 // (flat pieces of a round sea: at the horizon some are seen past the point where the round one would turn away. From over the water they are still its top: taken for its underside they were a dark line)
 float g=dot(V,up);vec3 n=length(uC)>uRW&&g>-.002?normalize(up-V*(g+.002)):up;
 gNP=wp;gLU=up;vec3 col=waterShade(wp,V,n,up,pow(vec3(.17,.36,.78),vec3(2.2)),dist,.85,al);
 if(vI>.5)col=glassIce(wp,V,n,up,vec4(.62,.78,.95,1.),6.,dist,1.,al);
 col=mix(col,skyFog(V,hazeUp(uCl[5].z>0.?hazePt(V,dist):up)),1.-exp(-dist*uFog-thick(wp,dist)));o=vec4(tmap(col),al);}
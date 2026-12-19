vec3 sc(vec2 uv){return min(texture(uSrc,uv).rgb,vec3(1.));}
float lu(vec3 c){return dot(c,vec3(.299,.587,.114));}
// FXAA (console-style): blur along the edge direction, keep the result only if it stays inside the local luma range
vec3 fxaa(vec2 uv,vec2 px){
 vec3 cM=sc(uv),cNW=sc(uv+px*vec2(-1,-1)),cNE=sc(uv+px*vec2(1,-1)),cSW=sc(uv+px*vec2(-1,1)),cSE=sc(uv+px*vec2(1,1));
 float lM=lu(cM),lNW=lu(cNW),lNE=lu(cNE),lSW=lu(cSW),lSE=lu(cSE),mn=min(lM,min(min(lNW,lNE),min(lSW,lSE))),mx=max(lM,max(max(lNW,lNE),max(lSW,lSE)));
 if(mx-mn<max(.0312,mx*.125))return cM;
 vec2 d=vec2(-((lNW+lNE)-(lSW+lSE)),(lNW+lSW)-(lNE+lSE));
 float rd=max((lNW+lNE+lSW+lSE)*.03125,1./128.),rc=1./(min(abs(d.x),abs(d.y))+rd);d=clamp(d*rc,-8.,8.)*px;
 vec3 a=.5*(sc(uv+d*(1./3.-.5))+sc(uv+d*(2./3.-.5))),b=a*.5+.25*(sc(uv-d*.5)+sc(uv+d*.5));float lb=lu(b);
 return(lb<mn||lb>mx)?a:b;}
void main(){vec2 uv=uvOf(),px=uO.xy;
 vec3 c=uFxaa>.5?fxaa(uv,px):sc(uv);
 // lower render resolution: the bilinear upscale softens the image, so sharpen a little (stronger the lower the scale)
 if(uRS<.99){vec3 nb=sc(uv+vec2(px.x,0.))+sc(uv-vec2(px.x,0.))+sc(uv+vec2(0.,px.y))+sc(uv-vec2(0.,px.y));c=clamp(c+(c-nb*.25)*(1.-uRS)*1.1,0.,1.);}
 vec4 cl=cloudAt(uv);c=mix(c,cl.rgb,cl.a);
 if(uBloomK>0.)c+=texture(uSrc2,uv).rgb*uBloomK;
 if(uRayK>0.&&!(uCM1.w>.5&&uBloomK>0.))c+=godRays(uSrc,uv)*uRayK; // (else they came with the bloom)
 o=vec4(c,1.);}
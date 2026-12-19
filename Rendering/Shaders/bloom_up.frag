void main(){vec2 uv=uvOf(),t=uO.xy;
 vec3 s=tx(uSrc,uv)*4.+(tx(uSrc,uv+vec2(t.x,0.))+tx(uSrc,uv-vec2(t.x,0.))+tx(uSrc,uv+vec2(0.,t.y))+tx(uSrc,uv-vec2(0.,t.y)))*2.
  +tx(uSrc,uv+t)+tx(uSrc,uv-t)+tx(uSrc,uv+vec2(t.x,-t.y))+tx(uSrc,uv+vec2(-t.x,t.y));
 // the step up to a quarter of the resolution brings the god rays along: they are smooth, and the last step up makes them smoother (uSrc2: the scene here)
 if(uWt>.5&&uWt<1.5&&uRayK>0.&&uBloomK>0.&&uCM1.w>.5)s+=godRays(uSrc2,uv)*(16.*uRayK/uBloomK);
 o=vec4(s/16.,1.);}
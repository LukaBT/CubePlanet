// the clouds' shadows as a map: how much sun comes through where its ray crosses the lower part of their layer, on a square of some kilometres round the
// camera (uCM0, uCM1: its axes; 1 over half its side). The ground, the water and what stands on them look it up (cloudSh)
out vec4 o;
void main(){vec2 m=(gl_FragCoord.xy*uO.xy*2.-1.)/uCM0.w;float rm=uRc0+(uRc1-uRc0)*.3;vec3 e1=uCM0.xyz,e2=uCM1.xyz;
 vec3 q=e1*m.x+e2*m.y+cross(e1,e2)*sqrt(max(rm*rm-dot(m,m),0.));o=vec4(1.-.8*smoothstep(0.,.35,cDensL(q,.3,0.)));}

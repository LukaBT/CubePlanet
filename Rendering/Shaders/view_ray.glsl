uniform vec3 uF,uRt,uUp;uniform float uTan,uAsp;in vec2 vQ;
vec3 viewRayAt(vec2 q){return normalize(uF+uRt*(q.x*uTan*uAsp)+uUp*(q.y*uTan));}
vec3 viewRay(){return viewRayAt(vQ);}

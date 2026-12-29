#version 450
layout(std140,set=0,binding=0) uniform Frame{
 mat4 uVP; mat4 uLV;
 vec3 uS; float uR; vec3 uC; float uAT; vec3 uWind; float uTime; vec3 uWdir; float uFog;
 vec3 uF; float uTan; vec3 uRt; float uAsp; vec3 uUp; float uShT; vec2 uScr; float uRc0; float uRc1;
 float uWA,uWL,uWK,uWD,uWTm,uWR0,uSea,uWR,uWF,uWC,uOvc,uStorm,uFlash,uSnow,uWet,uCov,uShOn,uCsOn,uWnd,uD,uNear,uRW,uCN,uCF;
 mat4 uPVP; mat4 uLV1; mat4 uLV2;
 vec3 uPC; float uSsr; vec2 uSunUV; float uRayK; float uBloomK;
 float uFxaa; float uShN; float uRS; float uAir;
 vec3 uWindW; float uCloudQ; vec3 uWindD; float uCloudOn;
 vec4 uDryM[20]; vec4 uDryN; uvec4 uDryB[512]; vec4 uCM0; vec4 uCM1; // uCM: the map of the clouds' shadows; uCM1.w: the cheaper effects (Settings.fullfx off)
 vec4 uSk[12]; vec4 uBd[64]; vec4 uRg[8]; vec4 uCm[6]; vec4 uBh[3]; vec4 uCl[6]; vec4 uWx[4]; vec4 uGx[37]; // uCl: the clouds (Clouds.cs): 0 the heaps' cover, size, density, how fast light is lost in them; 1 the flakes' foot, top, cover, size; 2 the veils' height, cover, size, density; 3 their colour, the flakes' density; 4 where in the noise this planet lies, its belts; 5 the weather's scale, a closed deck?
 // uGx: the galaxy and what stands out of it (Galaxy.Uniforms): 0 its map's layer in uSkyM (or -1), how many things; then 3 for each: the way to it, half its width; its colour times how bright, its kind + .9 how flat; the way of its long side, its seed
 // uWx: the weather (WeatherLook.Uniforms): 0 its map's layer in uSkyM (or -1), does snow or rain lie on the ground, the haze round the camera (1/m), how much of that is dust; 1 how high dust, fog, rain reach (from the middle), a world of dust?; 2 the dust's colour, lightning; 3 from where up there is rain
 // uBh: a black hole (the way to it, how far in its radii; its disc's axis, from where; to where, is there one), or w < 0: a pulsar's beam, how long; uRg: 2 a ring (its plane's axis, which body; from, to in the body's radii, how dense); uCm: 3 a comet (its way, how bright; its tail of gas; its tail of dust)
 // the sky of this world (Orrery.Uniforms): 0 the sun's light, its size; 1 the sky's blue, how many bodies; 2 its pale horizon; 3 dusk; 4 the light of the sky, how much the air reddens a low sun; 5 the sun's colour, how much of it is open; 6 the air's rim from space, how much of it; 7 the brightest body at night; 8 its light; 9 to 11 the world's axes among the stars. uBd: 4 a body
 // vessels afloat: their dry cells near the surface (Buoyancy.Masks: FrameUniforms)
};
layout(push_constant) uniform PC{ vec3 uO; float uWt; vec4 uK; vec4 uVO; vec4 uVA; }; // uVO, uVA: a vessel's water (MovingParts.DrawVesselWater)
layout(set=0,binding=1) uniform sampler2DArray uT;
layout(set=0,binding=2) uniform sampler2DArrayShadow uSh;
layout(set=0,binding=3) uniform sampler3D uN;
layout(set=0,binding=4) uniform sampler2D uFont;
layout(set=0,binding=5) uniform sampler2D uHist;
layout(set=0,binding=6) uniform sampler2D uHistD;
layout(set=1,binding=0) uniform sampler2D uSrc;
layout(set=1,binding=1) uniform sampler2D uSrc2;
layout(set=1,binding=2) uniform sampler2D uSrc3;
layout(set=1,binding=3) uniform sampler2D uSrc4;
layout(set=1,binding=4) uniform sampler2D uSrc5;
layout(set=0,binding=7) uniform sampler3D uCloudN;
layout(set=0,binding=8) uniform sampler2DArray uItems;
layout(set=0,binding=9) uniform sampler2DArray uE;
layout(set=0,binding=15) uniform sampler2D uCloudS;
layout(set=0,binding=16) uniform sampler2DArray uSkyM; // maps of the planets and moons in the sky
layout(set=0,binding=17) uniform sampler2DArray uTiles; // the ground on the map (UI only)

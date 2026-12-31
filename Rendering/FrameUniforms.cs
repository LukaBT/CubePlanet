using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Per-frame uniforms: one std140 block shared by every pipeline (layout in header.glsl).</summary>
public static class FrameUniforms
{
    /// <summary>The look of the sea: how long its waves are (1: as they are made) and how sharp their crests.</summary>
    const double WaveLen = 1, WaveCrest = 1.8;
    // ---------- per-frame uniforms: one std140 block shared by every pipeline (layout in Gpu.HEADER) ----------
    internal static void V3U(int i, double x, double y, double z) { UB[i] = (float)x; UB[i + 1] = (float)y; UB[i + 2] = (float)z; }
    /// <summary>Vessels afloat near the camera (up to 4): each one's frame (camera-relative point to its cells), the box of its mask and
    /// where its bits start; the bits (1: a dry cell, the planet's water not drawn there). Layout in header.glsl (uDryM, uDryN, uDryB).</summary>
    static readonly bool NoDryMask = Environment.GetEnvironmentVariable("CP_DRYMASK") == "0"; // (comparisons: the sea drawn inside hulls as before)
    static void DryMasks()
    {
        int nv = 0, word = 0; V3 cam = new(C.x, C.y, C.z);
        if (!NoDryMask) foreach (var (v, s) in Buoyancy.Masks(cam))
        {
            int cells = s.MSX * s.MSY * s.MSZ, words = (cells + 31) / 32; if (word + words > 2048) break;
            V3 d = cam - v.Pos; int b = 156 + nv * 20; V3[] E = { v.Ex, v.Ey, v.Ez };
            for (int i = 0; i < 3; i++) { V3U(b + i * 4, E[i].X, E[i].Y, E[i].Z); UB[b + i * 4 + 3] = (float)M.Dot(E[i], d); }
            UB[b + 12] = s.MX0; UB[b + 13] = s.MY0; UB[b + 14] = s.MZ0; UB[b + 15] = word * 32;
            UB[b + 16] = s.MSX; UB[b + 17] = s.MSY; UB[b + 18] = s.MSZ; UB[b + 19] = 0;
            for (int j = 0; j < words; j++) UB[240 + word + j] = BitConverter.Int32BitsToSingle((int)s.Mask[j]); // (raw bits: the shader reads them as uints)
            word += words; nv++;
        }
        UB[236] = nv; UB[237] = World.SeaId == Water ? 0 : 1; // (what the sea is of)
    }
    /// <summary>Half the side of the map of the clouds' shadows (m): what is farther off works its own out. 20 m a texel.</summary>
    const double CloudMapHalf = 10240; static V3 cm1, cm2, cmAt; static int cmAge = int.MaxValue / 2; internal static bool CloudMapDue;
    /// <summary>The map's axes, round where the sun's ray to the camera comes through the clouds (kilometres off while the sun is low); made anew when it moved, and every few frames as the clouds drift (Renderer.Render draws it then).</summary>
    static void CloudMap()
    {
        bool fast = SET.fullfx < .5; V3 c = new(C.x, C.y, C.z); double r = c.Len; bool on = fast && SET.clouds > 0 && Atmosphere.Cloudy && Clouds.Now.Heaps.Dense > 0 && r > R * .9 && r < RC0; CloudMapDue = false;
        if (on)
        {
            double rm = RC0 + (RC1 - RC0) * .3, b = M.Dot(c, SUN); V3 u = M.Nrm(c + SUN * (-b + Math.Sqrt(b * b - r * r + rm * rm)));
            if (++cmAge > 12 || (u * RC0 - cmAt).Len > 1500) { cmAge = 0; cmAt = u * RC0; cm1 = M.Nrm(Math.Abs(u.Y) < .9 ? M.Cross(new V3(0, 1, 0), u) : M.Cross(new V3(1, 0, 0), u)); cm2 = M.Cross(u, cm1); CloudMapDue = true; }
        }
        else cmAge = int.MaxValue / 2;
        V3U(2288, cm1.X, cm1.Y, cm1.Z); UB[2291] = on ? (float)(1 / CloudMapHalf) : 0; V3U(2292, cm2.X, cm2.Y, cm2.Z); UB[2295] = fast ? 1 : 0;
    }
    /// <summary>The map has to be drawn again (its picture was lost: the window changed its size).</summary>
    internal static void CloudMapLost() => cmAge = int.MaxValue / 2;
    internal static readonly float[] prevVP = new float[16]; internal static V3 prevC; internal static bool havePrev;
    internal static void FillUniforms(double fogK, double tn, double hz)
    {
        Array.Copy(C.vp, 0, UB, 0, 16); Array.Copy(cas[0].LV, 0, UB, 16, 16);
        // (round a star its middle is the sun, which would be under everything, and night everywhere: there the shaders get a place over a small ball on its day side)
        bool atStar = Orrery.AtStar || World.Rock; // (over a loose moon too: a ball as big as it would put all of one side of it into the night)
        V3 eye = atStar ? SUN * 3e6 : new V3(C.x, C.y, C.z), shift = eye - new V3(C.x, C.y, C.z); double ball = atStar ? 1e6 : R;
        V3U(32, SUN.X, SUN.Y, SUN.Z); UB[35] = (float)ball;
        V3U(36, eye.X, eye.Y, eye.Z); UB[39] = Atmosphere.Airless ? 0 : (float)Atmosphere.Top; // height of the air (glow and aurora shell); 0: none
        V3U(40, Math.Cos(Gone), Math.Sin(Gone), WeatherLook.SinceMap / (2 * Math.PI)); UB[43] = (float)(tn % 1000);
        V3U(44, windDir.X, windDir.Y, windDir.Z); UB[47] = (float)(fogK + WeatherLook.Haze);
        V3U(48, C.f.X, C.f.Y, C.f.Z); UB[51] = (float)Math.Tan(C.fov / 2);
        V3U(52, C.rt.X, C.rt.Y, C.rt.Z); UB[55] = (float)C.asp;
        V3U(56, C.up.X, C.up.Y, C.up.Z); UB[59] = 1f / SMS;
        UB[60] = VW; UB[61] = VH; UB[62] = (float)RC0; UB[63] = (float)RC1;
        UB[64] = (float)SET.wvA; UB[65] = (float)WaveLen; UB[66] = (float)WaveCrest; UB[67] = 0;
        UB[68] = (float)wvT; UB[69] = (float)ball; UB[70] = (float)Sky.Sea; UB[71] = 1;
        UB[72] = 1; UB[73] = 1; UB[74] = (float)Sky.Overcast; UB[75] = (float)WeatherLook.Rain;   // uStorm
        UB[76] = (float)WeatherLook.Flash; UB[77] = 0; UB[78] = 0; UB[79] = (float)(Clouds.Now?.Heaps.Cover ?? 0);                               // uFlash, uSnow, uWet, uCov
        UB[80] = shOn ? 1 : 0; UB[81] = SET.clouds > 0 && Atmosphere.Cloudy ? 1 : 0; UB[82] = (float)Sky.Leaves; UB[83] = (float)lodDelta;
        UB[84] = (float)Math.Max(0, (RD - 1) * CS); UB[85] = (float)(ball - .2); UB[86] = SET.clouds > 1 ? 14 : 8; UB[87] = (float)(SET.fog / (R * .35 + 250) * hz);
        // previous frame camera (screen-space reflections read last frame's image)
        if (!havePrev) { Array.Copy(C.vp, prevVP, 16); prevC = new V3(C.x, C.y, C.z); havePrev = true; }
        Array.Copy(prevVP, 0, UB, 88, 16); Array.Copy(cas[1].LV, 0, UB, 104, 16); Array.Copy(cas[2].LV, 0, UB, 120, 16);
        V3U(136, prevC.X + shift.X, prevC.Y + shift.Y, prevC.Z + shift.Z); // uPC (world position of last frame's camera)
        UB[139] = SET.ssr > .5 ? 1 : 0;
        // god rays: sun position on screen; fade when it leaves the screen, at night, in orbit and underwater
        double sx = 0, sy = 0, rk = 0;
        if (SET.godrays > .5 && !UI.underwater)
        {
            var m = C.vp; double cx = m[0] * SUN.X + m[4] * SUN.Y + m[8] * SUN.Z, cy = m[1] * SUN.X + m[5] * SUN.Y + m[9] * SUN.Z, cw = m[3] * SUN.X + m[7] * SUN.Y + m[11] * SUN.Z;
            if (cw > 1e-3)
            {
                sx = cx / cw * .5 + .5; sy = cy / cw * .5 + .5;
                double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z), se = (SUN.X * C.x + SUN.Y * C.y + SUN.Z * C.z) / r;
                double off = Math.Max(Math.Max(-sx, sx - 1), Math.Max(-sy, sy - 1));
                rk = 1.6 * M.Sm(-.05, .15, se) * (1 - M.Sm(0, .6, off)) * M.Sm(.02, .5, Air) * (1 - Orrery.Eclipse); // sunset colour fades with the air
            }
        }
        UB[140] = (float)sx; UB[141] = (float)sy; UB[142] = (float)rk; UB[143] = SET.bloom > .5 ? .14f : 0;
        UB[144] = SET.fxaa > .5 ? 1 : 0; UB[145] = shN; UB[146] = (float)Math.Clamp(SET.rscale, .25, 1); UB[147] = (float)Air; // uAir
        V3U(148, 0, Grown, 0); UB[151] = SET.clouds < 1.5 ? 24 : SET.clouds < 2.5 ? 40 : 64;
        V3U(152, 0, Frayed, 0); bool deep = UI.underwater && C.x * C.x + C.y * C.y + C.z * C.z < (R - 40) * (R - 40); UB[155] = SET.clouds > 0 && Atmosphere.Cloudy && !deep ? 1 : 0; /* (no clouds seen from deep in the sea) */
        CloudMap(); DryMasks(); Orrery.Uniforms(UB, 2296); Clouds.Uniforms(UB, 2668); WeatherLook.Uniforms(UB, 2692); Galaxy.Uniforms(UB, 2708);
        Gpu.WriteUbo(UB);
        Array.Copy(C.vp, prevVP, 16); prevC = new V3(C.x, C.y, C.z);
    }
}

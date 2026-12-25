namespace CubePlanet;

/// <summary>Camera movement and orientation (player, free camera) and the view-frustum test.</summary>
public static class Camera
{
    public static Cam C = new();
    public static double SENS = 1, FLYS = 20, spd = 1; // mouse sensitivity, fly speed, the free camera's speed set with the wheel (1: 12 m/s near the ground)
    internal static double visTan = 1;

    // ---------- camera ----------
    public static bool CoreView() => P.on && P.ready ? P.core : Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z) < CORE;
    /// <summary>Weightless free flight in space (no vessel aboard, not seated, not watching the launch): no up to level the view to, so it
    /// turns freely as inside the core. Floating aboard a vessel the view stays level to the floor chosen with B (P.gv), like walking:
    /// a free look there rolls a little with every diagonal mouse move and the picture ends up tilted.</summary>
    public static bool Weightless() => World.Void && Orrery.AtStar && !P.on && P.ride == null /* (between the planets the free camera has no ground to be level to: it turned away from the star it came to) */ || P.on && P.ready && !Pilot.Seated && !LaunchAutopilot.Watching && P.space && P.ride == null;
    public static void Turn(double yaw, double pitch)
    {
        C.f = M.Rot(C.f, C.u, -yaw); V3 r = M.Nrm(M.Cross(C.f, C.u));
        if (CoreView() || Weightless()) // inside the core there is no fixed horizon: look anywhere, pitch is not clamped
        {
            C.f = M.Nrm(M.Rot(C.f, r, pitch)); C.u = M.Nrm(M.Rot(C.u, r, pitch));
            double dd = M.Dot(C.u, C.f); C.u = M.Nrm(C.u - C.f * dd); return;
        }
        V3 p = M.Rot(C.f, r, pitch); if (Math.Abs(M.Dot(p, C.u)) < .995) C.f = p; C.f = M.Nrm(C.f);
    }
    /// <summary>How fast the free camera goes (m/s): walking a little fast near the ground, and from 60 m over it up as much faster as it is higher (a fifth of its
    /// height a second), so that what is below always goes by at the same rate. By its height over the sea, and 250 times faster on a planet of
    /// 300 km (it went with the planet's size), one touch of a key threw it kilometres away.</summary>
    public static double FreeSpeed(bool framed, bool sprint)
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); return 12 * spd * (framed ? 1 : Math.Max(1, Over(r - R, r) / 60)) * (sprint ? 5 : 1);
    }
    static double goF, goS, goU;
    /// <summary>A frame of the free camera: it gathers speed and comes to rest softly, in about a fifth of a second.</summary>
    public static void FreeMove(double fw, double sd, double up, bool level, bool framed, bool sprint, double dt)
    {
        double s = fw == 0 && sd == 0 && up == 0 ? 0 : FreeSpeed(framed, sprint), k = 1 - Math.Exp(-dt * 12), l = Math.Max(1, Math.Sqrt(fw * fw + sd * sd + up * up)) ; goF += (fw / l * s - goF) * k; goS += (sd / l * s - goS) * k; goU += (up / l * s - goU) * k;
        if (s == 0 && goF * goF + goS * goS + goU * goU < 1e-4) { goF = goS = goU = 0; return; } CamMove(goF * dt, goS * dt, goU * dt, level);
    }
    public static void CamMove(double fw, double sd, double up, bool level)
    {
        V3 f = C.f;
        if (level) { f = C.f - C.u * M.Dot(C.f, C.u); if (f.Len < 1e-6) f = C.f; f = M.Nrm(f); }
        V3 r = M.Nrm(M.Cross(C.f, C.u)); V3 mv = f * fw + r * sd + C.u * up;
        C.x += mv.X; C.y += mv.Y; C.z += mv.Z;
    }
    /// <summary>Over a place (the way to it from the planet's middle), looking north and a little down: where a world begins.</summary>
    public static void Over(V3 n)
    {
        double p = R + 40; C.x = n.X * p; C.y = n.Y * p; C.z = n.Z * p; C.u = n; V3 t = new V3(0, 1, 0) - n * n.Y; if (t.Len < .01) t = new V3(0, 0, 1) - n * n.Z;
        C.f = M.Nrm(M.Nrm(t) * .95 - n * .3); if (P.on && P.ready) ToPlayer();
    }
    public static void CamUpdate(double dt)
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z), alt = r - R;
        {
            V3? gT = null;
            if (Weightless()) { } // nothing levels the view
            else if ((P.on || P.ride != null) && P.ready && !LaunchAutopilot.Watching) { if (!P.core) gT = P.gv; } // free camera aboard: up is the vessel's
            else if (r >= CORE) gT = new V3(C.x / r, C.y / r, C.z / r);
            if (gT.HasValue)
            {
                V3 g = gT.Value; double ang = Math.Acos(M.Clamp(M.Dot(C.u, g), -1, 1));
                if (ang > 1e-9)
                {
                    V3 ax = M.Cross(C.u, g); if (M.Dot(ax, ax) < 1e-18) ax = M.Cross(C.f, C.u); ax = M.Nrm(ax);
                    double st = ang < 1e-4 ? ang : ang * Math.Min(1, dt * 12);
                    C.f = M.Nrm(M.Rot(C.f, ax, st)); C.u = M.Nrm(M.Rot(C.u, ax, st));
                }
            }
            C.near = P.on ? (P.fly ? .2 : .1) : Math.Max(.1, Over(alt, r) * .015) /* (deep down as near as on the ground: 28 km under Europa's ice the sea's floor was cut away) */; if (r < CORE + 40) C.near = .1; C.far = r + R + HMAX + 100;
            foreach (var v in Vessels.All) // a vessel near the camera high up (chase camera) must not be cut by a near plane grown with the height
            {
                double gap = (v.BoundsCentre - new V3(C.x, C.y, C.z)).Len - v.BoundsRadius;
                if (gap < C.near * 2) C.near = Math.Max(.1, Math.Min(C.near, gap * .5));
            }
        }
        C.rt = M.Nrm(M.Cross(C.f, C.u)); C.up = M.Cross(C.rt, C.f);
        visTan = Math.Tan(C.fov / 2);
        V3 lf = C.f, lu = C.u; if (Explosions.Shaking > 0)
        {   // a blast shakes the view (only as it is drawn: where it looks stays)
            double t = Environment.TickCount64 * .001, a = Explosions.Shaking * .25; lf = M.Nrm(lf + C.rt * (Math.Sin(t * 47) * a) + C.up * (Math.Sin(t * 61 + 1) * a)); lu = M.Nrm(lu + C.rt * (Math.Sin(t * 39 + 2) * a * .6)); lu = M.Nrm(lu - lf * M.Dot(lu, lf));
        }
        C.vp = M.Mul(M.VkPersp(C.fov, C.asp, C.near), M.Look(lf, lu));
    }
    /// <summary>How high the free camera is over what is under it (alt: over the sea's level). By its height over the sea alone, the near plane stood 24 m
    /// off on a mountain of 1,600 m and cut the hillside in front of it open.</summary>
    static double Over(double alt, double r) { if (TerrainV < 3 || World.Void || alt <= 0 || alt > HMAX * 4 + 2000) return alt; TerrainGen.Land(C.x / r, C.y / r, C.z / r, 40); return Math.Max(0, alt - Math.Max(0, gH)); }
    public static bool Vis(double wx, double wy, double wz, double rad)
    {
        V3 rel = new(wx - C.x, wy - C.y, wz - C.z); double dp = M.Dot(rel, C.f);
        if (dp < -rad || dp > C.far + rad) return false;
        // a sphere is out past a side of the view when it is more than its radius beyond that side's plane: |side offset| > depth tan +
        // rad / cos, the half-angle's cosine (2 rad was enough only for a narrow view: at 110 degrees a sphere beside the camera needs 2.7
        // rad, and nearby vessel sections at the screen's edges went missing). Never less than 2 rad, as before
        double th = visTan, ta = th * C.asp, d = Math.Max(dp, 0);
        return Math.Abs(M.Dot(rel, C.up)) <= d * th + rad * Math.Max(2, Math.Sqrt(1 + th * th)) && Math.Abs(M.Dot(rel, C.rt)) <= d * ta + rad * Math.Max(2, Math.Sqrt(1 + ta * ta));
    }

    public static void Drag(double dx, double dy, double s)
    {
        Turn(dx * .0025 * s * SENS, (Settings.SET.inverty > .5 ? dy : -dy) * .0025 * s * SENS);
    }
}

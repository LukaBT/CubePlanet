namespace CubePlanet;

/// <summary>Camera movement and orientation (player, free camera, orbit view) and the view-frustum test.</summary>
public static class Camera
{
    public static Cam C = new();
    public static double SENS = 1, FLYS = 20, spd = 1; // mouse sensitivity, fly speed, free-camera speed
    internal static double visTan = 1;

    // ---------- camera ----------
    public static bool CoreView() => P.on && P.ready ? P.core : Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z) < CORE;
    /// <summary>Weightless free flight in space (no vessel aboard, not seated, not watching the launch): no up to level the view to, so it
    /// turns freely as inside the core. Floating aboard a vessel the view stays level to the floor chosen with B (P.gv), like walking:
    /// a free look there rolls a little with every diagonal mouse move and the picture ends up tilted.</summary>
    public static bool Weightless() => P.on && P.ready && !Pilot.Seated && !LaunchAutopilot.Watching && P.space && P.ride == null;
    public static void Turn(double yaw, double pitch)
    {
        C.f = M.Rot(C.f, C.u, -yaw); V3 r = M.Nrm(M.Cross(C.f, C.u));
        if (!C.orbit && (CoreView() || Weightless())) // inside the core there is no fixed horizon: look anywhere, pitch is not clamped
        {
            C.f = M.Nrm(M.Rot(C.f, r, pitch)); C.u = M.Nrm(M.Rot(C.u, r, pitch));
            double dd = M.Dot(C.u, C.f); C.u = M.Nrm(C.u - C.f * dd); return;
        }
        V3 p = M.Rot(C.f, r, pitch); if (Math.Abs(M.Dot(p, C.u)) < .995) C.f = p; C.f = M.Nrm(C.f);
    }
    public static void CamMove(double fw, double sd, double up, bool level)
    {
        V3 f = C.f;
        if (level) { f = C.f - C.u * M.Dot(C.f, C.u); if (f.Len < 1e-6) f = C.f; f = M.Nrm(f); }
        V3 r = M.Nrm(M.Cross(C.f, C.u)); V3 mv = f * fw + r * sd + C.u * up;
        C.x += mv.X; C.y += mv.Y; C.z += mv.Z;
    }
    public static void SetOrbit(bool on)
    {
        if (on)
        {
            double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); V3 n = new(C.x / r, C.y / r, C.z / r);
            C.lat = Math.Asin(M.Clamp(n.Y, -1, 1)); C.lon = Math.Atan2(n.X, n.Z); C.d = Math.Max(R * 3, r); C.orbit = true;
        }
        else
        {
            double cl = Math.Cos(C.lat); V3 n = new(cl * Math.Sin(C.lon), Math.Sin(C.lat), cl * Math.Cos(C.lon)); double p = R + 40;
            C.x = n.X * p; C.y = n.Y * p; C.z = n.Z * p; C.u = n;
            V3 t = new V3(0, 1, 0) - n * n.Y; if (t.Len < .01) t = new V3(0, 0, 1) - n * n.Z;
            C.f = M.Nrm(M.Nrm(t) * .95 - n * .3); C.orbit = false;
            if (P.on && P.ready) ToPlayer();
        }
    }
    public static void CamUpdate(double dt)
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z), alt = r - R;
        if (C.orbit)
        {
            double cl = Math.Cos(C.lat); V3 n = new(cl * Math.Sin(C.lon), Math.Sin(C.lat), cl * Math.Cos(C.lon));
            C.x = n.X * C.d; C.y = n.Y * C.d; C.z = n.Z * C.d; C.f = -n; C.u = new V3(0, 1, 0);
            C.near = Math.Max(1, (C.d - R) * .05); C.far = C.d + R * 1.5;
        }
        else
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
            C.near = P.on ? (P.fly ? .2 : .1) : Math.Max(.1, Math.Abs(Over(alt, r)) * .015); if (r < CORE + 40) C.near = .1; C.far = r + R + HMAX + 100;
            foreach (var v in Vessels.All) // a vessel near the camera high up (chase camera) must not be cut by a near plane grown with the height
            {
                double gap = (v.BoundsCentre - new V3(C.x, C.y, C.z)).Len - v.BoundsRadius;
                if (gap < C.near * 2) C.near = Math.Max(.1, Math.Min(C.near, gap * .5));
            }
        }
        C.rt = M.Nrm(M.Cross(C.f, C.u)); C.up = M.Cross(C.rt, C.f);
        visTan = Math.Tan(C.fov / 2);
        V3 lf = C.f, lu = C.u; if (Explosions.Shaking > 0 && !C.orbit)
        {   // a blast shakes the view (only as it is drawn: where it looks stays)
            double t = Environment.TickCount64 * .001, a = Explosions.Shaking * .25; lf = M.Nrm(lf + C.rt * (Math.Sin(t * 47) * a) + C.up * (Math.Sin(t * 61 + 1) * a)); lu = M.Nrm(lu + C.rt * (Math.Sin(t * 39 + 2) * a * .6)); lu = M.Nrm(lu - lf * M.Dot(lu, lf));
        }
        C.vp = M.Mul(M.VkPersp(C.fov, C.asp, C.near), M.Look(lf, lu));
    }
    /// <summary>How high the free camera is over what is under it (alt: over the sea's level). By its height over the sea alone, the near plane stood 24 m
    /// off on a mountain of 1,600 m and cut the hillside in front of it open.</summary>
    static double Over(double alt, double r) { if (TerrainV < 3 || alt <= 0 || alt > HMAX * 4 + 2000) return alt; TerrainGen.Land(C.x / r, C.y / r, C.z / r, 40); return Math.Max(0, alt - Math.Max(0, gH)); }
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

    public static void Zoom(double k) { C.d = Math.Min(R * 14, C.d * k); if (C.d < R + 60) SetOrbit(false); }
    public static void Drag(double dx, double dy, double s)
    {
        if (C.orbit) { C.lon -= dx * .004 * s; C.lat = M.Clamp(C.lat + dy * .004 * s, -1.5, 1.5); }
        else Turn(dx * .0025 * s * SENS, -dy * .0025 * s * SENS);
    }
}

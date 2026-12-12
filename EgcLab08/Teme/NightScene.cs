// Tema laboratorului 8: varianta A – o scenă de noapte (piațetă cu fântână, felinare, lună și lanternă).
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema, varianta A: o piațetă noaptea, luminată în fragment shader (phong.vert + noapte.frag, Blinn-Phong,
/// world space) de trei feluri de lumină:
///   - LUNA: lumină direcțională, slabă și albăstruie (doar o direcție, fără atenuare); se vede și luna pe cer;
///   - 4 FELINARE: lumini punctiforme cu atenuare; pozițiile și intensitățile se trimit ca tablouri de uniforme
///     (uLampPos[i], uLampPower[i]); tasta J le aprinde / stinge lin, pe rând (Tween pe intensitate);
///     becurile sunt sfere mici fără lumină, a căror luminozitate urmează intensitatea felinarului;
///     bonus: felinarele pâlpâie ușor, fiecare în alt ritm;
///   - LANTERNA: lumină spot legată de cameră (din Camera.Position spre Camera.Target), con cu margine netedă;
///     tasta U o aprinde / stinge (Tween).
/// Bonus: ferestrele caselor sunt luminate (uniforma uEmission); tasta C le aprinde / stinge (Tween).
/// Obiecte scalate NEUNIFORM (matricea normalelor contează): coroanele copacilor (elipsoizi) și cupa fântânii.
/// Parametri reglabili cu săgețile: lumini.uMoonStrength, lumini.uSpotAngle, lumini.uAmbientLevel, metal.uKs, metal.uShininess.
/// </summary>
public sealed class NightScene : Scene
{
    private const string ToggleLamps = "felinarele: aprinse / stinse (pe rând)";
    private const string ToggleFlashlight = "lanterna: aprinsă / stinsă";
    private const string ToggleWindows = "ferestrele: aprinse / stinse";

    private const int LampCount = 4;   // la fel ca LAMPS din noapte.frag

    // Culorile luminilor.
    private static readonly Vector3 MoonColor = new(0.55f, 0.65f, 1.0f);
    private static readonly Vector3 AmbientColor = new(0.05f, 0.06f, 0.10f);
    private static readonly Vector3 LampColor = new Vector3(1.0f, 0.75f, 0.42f) * 1.6f;
    private static readonly Vector3 LampAttenuation = new(1.0f, 0.35f, 0.25f);
    private static readonly Vector3 SpotColor = new Vector3(1.0f, 0.97f, 0.9f) * 1.8f;
    private static readonly Vector3 WindowColor = new Vector3(1.0f, 0.72f, 0.35f) * 0.9f;

    // Direcția în care merge lumina lunii (de la lună spre scenă); luna se vede pe cer în direcția opusă.
    private static readonly Vector3 MoonDir = Vector3.Normalize(new Vector3(0.45f, -0.35f, 0.82f));
    private const float MoonDistance = 80.0f;

    // Materialul "lumini" nu desenează nimic: ține parametrii scenei (reglabili cu săgețile, afișați la I).
    private Material _lights = null!;
    // Materialele desenate cu noapte.frag: primesc toate uniformele luminilor la fiecare cadru.
    private readonly List<Material> _lit = new();
    private Material _windows = null!;

    // Felinarele.
    private readonly Vector3[] _lampPos = new Vector3[LampCount];
    private readonly Tween[] _lampTween = new Tween[LampCount];
    private readonly float[] _lampDelay = new float[LampCount];
    private readonly bool[] _lampPending = new bool[LampCount];
    private readonly float[] _lampPower = new float[LampCount];   // intensitatea finală (Tween × pâlpâire)
    private readonly SceneObject[] _bulbs = new SceneObject[LampCount];
    private bool _lampsOn = true;

    // Lanterna și ferestrele.
    private readonly Tween _spotTween = Tween.Float(0.0f, 0.0f, 0.001f, Easing.EaseInOut);
    private bool _spotOn;
    private readonly Tween _windowTween = Tween.Float(1.0f, 1.0f, 0.001f, Easing.EaseInOut);
    private bool _windowsOn = true;

    private SceneObject _moon = null!;
    private float _time;   // timpul de JOC al scenei (pentru pâlpâire): se oprește în pauză

    public override string Name => "tema A: noapte";

    public override IEnumerable<string> ActionNames => new[] { ToggleLamps, ToggleFlashlight, ToggleWindows };

    public override string Status =>
        $"felinare: {(_lampsOn ? "aprinse" : "stinse")} | lanternă: {(_spotOn ? "aprinsă" : "stinsă")} | " +
        $"ferestre: {(_windowsOn ? "aprinse" : "stinse")}";

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 4.5f, 16.0f);
        CameraTarget = new Vector3(0.0f, 2.5f, -2.0f);

        input.Bind(ToggleLamps, Keys.J);
        input.Bind(ToggleFlashlight, Keys.U);
        input.Bind(ToggleWindows, Keys.C);

        // --- Materialele ------------------------------------------------------------------------
        _lights = AddMaterial("lumini", "phong.vert", "noapte.frag")
            .Param("uMoonStrength", 0.0f, 1.0f, 0.35f)
            .Param("uSpotAngle", 5.0f, 45.0f, 18.0f)
            .Param("uAmbientLevel", 0.0f, 3.0f, 1.0f);

        Material stone = AddLit("piatră", ks: 0.15f, shininess: 16.0f);
        Material plaster = AddLit("tencuială", ks: 0.05f, shininess: 8.0f);
        Material metal = AddLit("metal", ks: 0.9f, shininess: 96.0f)
            .Param("uKs", 0.0f, 1.5f, 0.9f)
            .Param("uShininess", 1.0f, 256.0f, 96.0f);
        Material water = AddLit("apă", ks: 1.2f, shininess: 256.0f);
        _windows = AddLit("ferestre", ks: 0.8f, shininess: 128.0f);

        // --- Formele ----------------------------------------------------------------------------
        Mesh quad = AddMesh(Shapes.Quad(40.0f, 40.0f));
        Mesh cube = AddMesh(Shapes.Cube());
        Mesh cylinder = AddMesh(Shapes.Cylinder(1.0f, 1.0f, 40));
        Mesh sphere = AddMesh(Shapes.Sphere(1.0f, 48, 24));
        Mesh bulb = AddMesh(Shapes.Sphere(0.2f, 16, 8));

        // --- Pavajul ----------------------------------------------------------------------------
        SceneObject ground = AddObject("pavaj", quad, stone);
        ground.Transform.Rotation = new Vector3(-90, 0, 0);   // din planul XY în planul XZ, cu fața în sus
        ground.Tint = new Color4(0.36f, 0.36f, 0.40f, 1.0f);
        ground.ShowNormals = false;

        // --- Fântâna din mijloc -----------------------------------------------------------------
        var stoneColor = new Color4(0.62f, 0.60f, 0.56f, 1.0f);
        Place(AddObject("fântână: bazin", cylinder, stone), new Vector3(0, 0.3f, 0), new Vector3(1.8f, 0.6f, 1.8f), stoneColor);
        Place(AddObject("fântână: apă", cylinder, water), new Vector3(0, 0.58f, 0), new Vector3(1.6f, 0.05f, 1.6f),
              new Color4(0.10f, 0.22f, 0.35f, 1.0f));
        Place(AddObject("fântână: coloană", cylinder, stone), new Vector3(0, 1.1f, 0), new Vector3(0.22f, 1.6f, 0.22f), stoneColor);
        // Cupa: o sferă turtită (scalare NEUNIFORMĂ).
        Place(AddObject("fântână: cupă", sphere, stone), new Vector3(0, 1.95f, 0), new Vector3(0.75f, 0.25f, 0.75f), stoneColor);

        // --- Casele -----------------------------------------------------------------------------
        AddHouse(new Vector3(-7.0f, 0, -10.0f), 5.0f, 4.0f, 4.0f, 0, new Color4(0.75f, 0.62f, 0.48f, 1.0f), plaster, cube);
        AddHouse(new Vector3(0.0f, 0, -10.5f), 6.0f, 5.5f, 4.5f, 0, new Color4(0.70f, 0.72f, 0.66f, 1.0f), plaster, cube);
        AddHouse(new Vector3(7.0f, 0, -10.0f), 5.0f, 3.6f, 4.0f, 0, new Color4(0.78f, 0.55f, 0.50f, 1.0f), plaster, cube);
        AddHouse(new Vector3(-12.0f, 0, -1.0f), 6.0f, 4.5f, 4.0f, 90, new Color4(0.66f, 0.66f, 0.78f, 1.0f), plaster, cube);
        AddHouse(new Vector3(12.0f, 0, -1.0f), 6.0f, 4.0f, 4.0f, -90, new Color4(0.80f, 0.74f, 0.55f, 1.0f), plaster, cube);

        // --- Copacii: trunchi + coroană elipsoidală (scalare NEUNIFORMĂ) ------------------------
        foreach (Vector3 p in new[] { new Vector3(-8, 0, 4), new Vector3(8, 0, 4), new Vector3(-6.5f, 0, -5), new Vector3(6.5f, 0, -5) })
        {
            Place(AddObject("copac: trunchi", cylinder, plaster), p + new Vector3(0, 0.9f, 0), new Vector3(0.18f, 1.8f, 0.18f),
                  new Color4(0.35f, 0.24f, 0.16f, 1.0f));
            Place(AddObject("copac: coroană", sphere, plaster), p + new Vector3(0, 2.8f, 0), new Vector3(1.1f, 1.6f, 1.1f),
                  new Color4(0.18f, 0.40f, 0.20f, 1.0f));
        }

        // --- Băncile ----------------------------------------------------------------------------
        var wood = new Color4(0.45f, 0.30f, 0.18f, 1.0f);
        foreach (float x in new[] { -3.2f, 3.2f })
        {
            Place(AddObject("bancă", cube, plaster), new Vector3(x, 0.45f, 3.0f), new Vector3(1.6f, 0.1f, 0.5f), wood);
            Place(AddObject("bancă: spătar", cube, plaster), new Vector3(x, 0.8f, 3.25f), new Vector3(1.6f, 0.5f, 0.08f), wood);
            foreach (float dx in new[] { -0.7f, 0.7f })
            {
                Place(AddObject("bancă: picior", cube, metal), new Vector3(x + dx, 0.2f, 3.0f), new Vector3(0.08f, 0.4f, 0.45f),
                      new Color4(0.2f, 0.2f, 0.22f, 1.0f));
            }
        }

        // --- Felinarele: stâlp de metal + căciulă + bec (sferă fără lumină) ---------------------
        var iron = new Color4(0.22f, 0.23f, 0.25f, 1.0f);
        Vector3[] posts = { new(-4.5f, 0, 4.5f), new(4.5f, 0, 4.5f), new(4.5f, 0, -4.5f), new(-4.5f, 0, -4.5f) };
        for (int i = 0; i < LampCount; i++)
        {
            Vector3 p = posts[i];
            Place(AddObject($"felinar {i + 1}: stâlp", cylinder, metal), p + new Vector3(0, 1.5f, 0), new Vector3(0.08f, 3.0f, 0.08f), iron);
            Place(AddObject($"felinar {i + 1}: căciulă", cube, metal), p + new Vector3(0, 3.3f, 0), new Vector3(0.45f, 0.08f, 0.45f), iron);

            _lampPos[i] = p + new Vector3(0, 3.05f, 0);
            _bulbs[i] = AddObject($"felinar {i + 1}: bec", bulb);   // fără material: shaderul de bază, fără lumină
            _bulbs[i].Transform.Position = _lampPos[i];
            _bulbs[i].ShowNormals = false;

            _lampTween[i] = Tween.Float(1.0f, 1.0f, 0.001f, Easing.EaseInOut);
        }

        // --- Luna: o sferă mare, departe, în direcția din care vine lumina -----------------------
        _moon = AddObject("luna", sphere);
        _moon.Transform.Position = -MoonDir * MoonDistance;
        _moon.Transform.Scale = new Vector3(3.5f);
        _moon.ShowNormals = false;
    }

    /// <summary>Un material desenat cu noapte.frag (uKs, uShininess fixe; fără emisie).</summary>
    private Material AddLit(string name, float ks, float shininess)
    {
        Material m = AddMaterial(name, "phong.vert", "noapte.frag");
        m.Uniforms.Set("uKs", ks);
        m.Uniforms.Set("uShininess", shininess);
        m.Uniforms.Set("uEmission", Vector3.Zero);
        _lit.Add(m);
        return m;
    }

    private static void Place(SceneObject obj, Vector3 position, Vector3 scale, Color4 tint)
    {
        obj.Transform.Position = position;
        obj.Transform.Scale = scale;
        obj.Tint = tint;
    }

    /// <summary>Rotește vectorul <paramref name="v"/> cu <paramref name="degrees"/> grade în jurul axei Y (ca Transform3D).</summary>
    private static Vector3 RotateY(Vector3 v, float degrees)
    {
        float a = MathHelper.DegreesToRadians(degrees);
        float c = MathF.Cos(a), s = MathF.Sin(a);
        return new Vector3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
    }

    /// <summary>
    /// O casă: pereții (cub scalat neuniform), acoperișul în două ape (cub scalat, apoi rotit 45° în jurul axei X),
    /// ușa și ferestrele pe fața din față (+Z înainte de rotirea cu <paramref name="yaw"/> grade în jurul axei Y).
    /// </summary>
    private void AddHouse(Vector3 basePos, float width, float height, float depth, float yaw, Color4 wall, Material plaster, Mesh cube)
    {
        SceneObject walls = AddObject("casă: pereți", cube, plaster);
        walls.Transform.Position = basePos + new Vector3(0, height / 2, 0);
        walls.Transform.Scale = new Vector3(width, height, depth);
        walls.Transform.Rotation = new Vector3(0, yaw, 0);
        walls.Tint = wall;

        // Cubul cu latura r, rotit 45°, are jumătatea diagonalei r / √2: cu r = depth / √2 acoperă exact adâncimea.
        float r = depth / MathF.Sqrt(2.0f) * 1.08f;
        SceneObject roof = AddObject("casă: acoperiș", cube, plaster);
        roof.Transform.Position = basePos + new Vector3(0, height, 0);
        roof.Transform.Scale = new Vector3(width + 0.4f, r, r);
        roof.Transform.Rotation = new Vector3(45, yaw, 0);
        roof.Tint = new Color4(0.45f, 0.20f, 0.15f, 1.0f);

        float front = depth / 2 + 0.03f;
        SceneObject door = AddObject("casă: ușă", cube, plaster);
        door.Transform.Position = basePos + RotateY(new Vector3(0, 0.8f, front), yaw);
        door.Transform.Scale = new Vector3(0.9f, 1.6f, 0.06f);
        door.Transform.Rotation = new Vector3(0, yaw, 0);
        door.Tint = new Color4(0.30f, 0.18f, 0.10f, 1.0f);

        // Ferestrele: pe parter lângă ușă, apoi câte un rând la fiecare etaj care încape.
        var windows = new List<Vector3> { new(-width / 4 - 0.3f, 1.5f, front), new(width / 4 + 0.3f, 1.5f, front) };
        for (float y = 3.2f; y + 0.6f < height; y += 1.7f)
        {
            for (int k = -1; k <= 1; k++)
            {
                windows.Add(new Vector3(k * width / 3.2f, y, front));
            }
        }
        foreach (Vector3 w in windows)
        {
            SceneObject win = AddObject("casă: fereastră", cube, _windows);
            win.Transform.Position = basePos + RotateY(w, yaw);
            win.Transform.Scale = new Vector3(0.7f, 0.9f, 0.05f);
            win.Transform.Rotation = new Vector3(0, yaw, 0);
            win.Tint = new Color4(0.15f, 0.17f, 0.22f, 1.0f);   // sticlă închisă la culoare (când e stinsă)
        }
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);
        _time += dt;

        // --- Tastele: tranziții Tween pe intensități ---------------------------------------------
        if (input.WasPressed(ToggleLamps))
        {
            _lampsOn = !_lampsOn;
            for (int i = 0; i < LampCount; i++)
            {
                _lampDelay[i] = i * 0.6f;   // pe rând: fiecare felinar pornește la 0.6 s după cel dinainte
                _lampPending[i] = true;
            }
            ConsolePanel.PrintMessage($"felinarele se {(_lampsOn ? "aprind" : "sting")}, pe rând");
        }
        if (input.WasPressed(ToggleFlashlight))
        {
            _spotOn = !_spotOn;
            _spotTween.GoTo(_spotOn ? 1.0f : 0.0f, 0.4f);
            ConsolePanel.PrintMessage($"lanterna: {(_spotOn ? "aprinsă" : "stinsă")}");
        }
        if (input.WasPressed(ToggleWindows))
        {
            _windowsOn = !_windowsOn;
            _windowTween.GoTo(_windowsOn ? 1.0f : 0.0f, 1.5f);
            ConsolePanel.PrintMessage($"ferestrele: {(_windowsOn ? "aprinse" : "stinse")}");
        }

        // --- Felinarele: întârzierea, Tween-ul și pâlpâirea (toate cu timpul de joc) -------------
        for (int i = 0; i < LampCount; i++)
        {
            if (_lampPending[i])
            {
                _lampDelay[i] -= dt;
                if (_lampDelay[i] <= 0.0f)
                {
                    _lampTween[i].GoTo(_lampsOn ? 1.0f : 0.0f, 1.0f);
                    _lampPending[i] = false;
                }
            }
            _lampTween[i].Update(dt);
            _lampPower[i] = _lampTween[i].Scalar * Flicker(i);

            // Becul: luminozitatea urmează intensitatea felinarului (stins = sticlă cenușie).
            Vector3 glow = Vector3.Lerp(new Vector3(0.18f, 0.18f, 0.2f), new Vector3(1.0f, 0.85f, 0.55f), _lampPower[i]);
            _bulbs[i].Tint = new Color4(glow.X, glow.Y, glow.Z, 1.0f);
        }
        _spotTween.Update(dt);
        _windowTween.Update(dt);

        // Luna de pe cer: mai strălucitoare când lumina ei este mai puternică.
        float moonGlow = 0.35f + 0.65f * MoonStrength;
        _moon.Tint = new Color4(0.88f * moonGlow, 0.92f * moonGlow, 1.0f * moonGlow, 1.0f);

        // --- Uniformele luminilor, trimise fiecărui material desenat cu noapte.frag ------------
        // (nu în uniformele CADRULUI: acelea ajung la toate programele, iar basic.frag nu le are)
        _windows.Uniforms.Set("uEmission", WindowColor * _windowTween.Scalar);
        foreach (Material m in _lit)
        {
            SetLightUniforms(m.Uniforms);
        }
    }

    /// <summary>Bonus: pâlpâirea felinarului <paramref name="i"/>: două sinusoide, cu frecvențe diferite pentru fiecare felinar.</summary>
    private float Flicker(int i)
    {
        float slow = 0.5f + 0.5f * MathF.Sin(_time * (2.1f + 0.9f * i) + 1.7f * i);
        float dip = MathF.Pow(MathF.Max(0.0f, MathF.Sin(_time * (0.7f + 0.35f * i) + 2.3f * i)), 12.0f);
        return 1.0f - 0.07f * slow - 0.25f * dip;
    }

    private float MoonStrength => _lights.Uniforms.Get<float>("uMoonStrength");
    private float SpotAngle => _lights.Uniforms.Get<float>("uSpotAngle");
    private float AmbientLevel => _lights.Uniforms.Get<float>("uAmbientLevel");

    private void SetLightUniforms(UniformSet u)
    {
        u.Set("uAmbient", AmbientColor * AmbientLevel);

        // Luna: direcțională.
        u.Set("uMoonDir", MoonDir);
        u.Set("uMoonColor", MoonColor);
        u.Set("uMoonStrength", MoonStrength);

        // Felinarele: tablouri de uniforme, element cu element.
        for (int i = 0; i < LampCount; i++)
        {
            u.Set($"uLampPos[{i}]", _lampPos[i]);
            u.Set($"uLampPower[{i}]", _lampPower[i]);
        }
        u.Set("uLampColor", LampColor);
        u.Set("uLampAttenuation", LampAttenuation);

        // Lanterna: din poziția camerei spre ținta ei.
        u.Set("uSpotPos", Camera.Position);
        u.Set("uSpotDir", Vector3.Normalize(Camera.Target - Camera.Position));
        u.Set("uSpotColor", SpotColor);
        u.Set("uSpotPower", _spotTween.Scalar);
        u.Set("uSpotAngle", SpotAngle);
    }

    public override IEnumerable<string> Describe()
    {
        yield return $"Obiecte        : {Objects.Count}   materiale: {Materials.Count}";
        yield return $"Luna           : direcția ({MoonDir.X:0.00}, {MoonDir.Y:0.00}, {MoonDir.Z:0.00}), intensitatea {MoonStrength:0.00}";
        yield return $"Felinare       : {(_lampsOn ? "aprinse" : "stinse")}, intensități " +
                     string.Join(", ", _lampPower.Select(p => p.ToString("0.00")));
        yield return $"Lanterna       : {(_spotOn ? "aprinsă" : "stinsă")} ({_spotTween.Scalar:0.00}), unghiul conului {SpotAngle:0.0}°";
        yield return $"Ferestre       : {(_windowsOn ? "aprinse" : "stinse")} ({_windowTween.Scalar:0.00})";
    }
}

using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema, varianta A: un ceas analogic desenat în întregime de un fragment shader (clock.frag),
/// pe un singur dreptunghi transparent în afara cadranului.
/// C# calculează doar valori: unghiurile acelor (din timpul de JOC), culorile temei (Tween zi ↔ noapte)
/// și faza lunii (bonus), și le trimite ca uniforme.
///   Space – tema de zi / noapte (tranziție lină, Tween pe patru culori și pe uNight);
///   T     – ceasul sare o oră înainte (acele se rotesc lin, Tween EaseInOut).
/// Ora de pornire este ora calculatorului; de acolo ceasul avansează cu timpul de joc,
/// deci pauza (P) îl oprește, iar [ și ] îl încetinesc / accelerează.
/// </summary>
public sealed class ClockScene : Scene
{
    private const string ToggleNight = "ceas: zi / noapte";
    private const string AddHour = "ceas: +1 oră";

    private const float SecondJump = 0.15f;      // durata "săriturii" secundarului, în secunde
    private const float ThemeDuration = 1.2f;
    private const float HourDuration = 1.5f;
    private const double SynodicMonth = 29.530588853;   // zile între două luni noi
    private static readonly DateTime KnownNewMoon = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    // Tema: fața, cerneala (gradații, ace), accentul (secundarul), rama.
    private static readonly Vector3[] Day =
    {
        new(0.96f, 0.94f, 0.88f), new(0.12f, 0.13f, 0.16f), new(0.85f, 0.16f, 0.12f), new(0.74f, 0.60f, 0.34f),
    };
    private static readonly Vector3[] Night =
    {
        new(0.06f, 0.08f, 0.14f), new(0.70f, 0.76f, 0.86f), new(1.00f, 0.55f, 0.15f), new(0.36f, 0.40f, 0.48f),
    };
    private static readonly string[] ThemeUniforms = { "uFaceColor", "uInkColor", "uAccentColor", "uRimColor" };

    private Material _clock = null!;
    private readonly Tween[] _theme = new Tween[4];
    private Tween _night = null!;               // 0 = zi, 1 = noapte (Tween.Float)
    private Tween _offset = null!;              // secunde adăugate cu T (Tween.Float)
    private bool _isNight;

    private DateTime _start;                    // ora calculatorului la pornire
    private double _elapsed;                    // timpul de joc scurs de atunci, în secunde

    public override string Name => "temă: ceasul";

    public override IEnumerable<string> ActionNames => new[] { ToggleNight, AddHour };

    private DateTime Now => _start.AddSeconds(_elapsed + _offset.Scalar);

    public override string Status => $"{Now:HH:mm:ss} | {(_isNight ? "noapte" : "zi")} | luna: {MoonName(MoonPhase(Now))}";

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 0.0f, 2.7f);
        CameraTarget = Vector3.Zero;

        input.Bind(ToggleNight, Keys.Space);
        input.Bind(AddHour, Keys.T);

        Mesh quad = AddMesh(Shapes.Quad(2.0f, 2.0f));

        _clock = AddMaterial("ceas", "procedural.vert", "clock.frag")
            .Param("uRimWidth", 0.02f, 0.15f, 0.07f)
            .Param("uHandWidth", 0.008f, 0.04f, 0.018f)
            .Param("uShowMoon", 0, 1, 1);
        _clock.Transparent = true;   // în afara cadranului alfa = 0

        for (int i = 0; i < 4; i++)
        {
            _theme[i] = new Tween(Day[i], Day[i], ThemeDuration, Easing.EaseInOut);
            _clock.Uniforms.Set(ThemeUniforms[i], Day[i]);
        }
        _night = Tween.Float(0.0f, 0.0f, ThemeDuration, Easing.EaseInOut);
        _offset = Tween.Float(0.0f, 0.0f, HourDuration, Easing.EaseInOut);

        _start = DateTime.Now;
        _elapsed = 0.0;
        UpdateUniforms();

        AddObject("ceas", quad, _clock);
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);
        _elapsed += dt;   // timpul de JOC: 0 în pauză, scalat cu [ și ]

        if (input.WasPressed(ToggleNight))
        {
            _isNight = !_isNight;
            Vector3[] target = _isNight ? Night : Day;
            for (int i = 0; i < 4; i++) _theme[i].GoTo(target[i], ThemeDuration);
            _night.GoTo(_isNight ? 1.0f : 0.0f, ThemeDuration);
            ConsolePanel.PrintMessage($"ceas: tema de {(_isNight ? "noapte" : "zi")}");
        }
        if (input.WasPressed(AddHour))
        {
            // Pornim din ținta curentă (nu din valoarea de pe drum): apăsări repetate adună câte o oră.
            _offset.GoTo(_offset.To.X + 3600.0f, HourDuration);
            ConsolePanel.PrintMessage("ceas: +1 oră");
        }

        for (int i = 0; i < 4; i++) _theme[i].Update(dt);
        _night.Update(dt);
        _offset.Update(dt);

        UpdateUniforms();
    }

    private void UpdateUniforms()
    {
        DateTime now = Now;
        double seconds = now.TimeOfDay.TotalSeconds;   // 0 .. 86400

        // Orarul și minutarul se mișcă continuu.
        double hours = seconds / 3600.0 % 12.0;
        double minutes = seconds / 60.0 % 60.0;
        float hourAngle = (float)(hours / 12.0 * MathHelper.TwoPi);
        float minuteAngle = (float)(minutes / 60.0 * MathHelper.TwoPi);

        // Secundarul stă pe loc și "sare" o dată pe secundă: în primele SecondJump secunde
        // ale fiecărei secunde trece de la gradația precedentă la cea curentă, cu EaseOut.
        double s = seconds % 60.0;
        double whole = Math.Floor(s);
        float jump = Easing.EaseOut(MathF.Min((float)(s - whole) / SecondJump, 1.0f));
        float secondAngle = (float)((whole - 1.0 + jump) / 60.0 * MathHelper.TwoPi);

        _clock.Uniforms.Set("uHourAngle", hourAngle);
        _clock.Uniforms.Set("uMinuteAngle", minuteAngle);
        _clock.Uniforms.Set("uSecondAngle", secondAngle);

        for (int i = 0; i < 4; i++) _clock.Uniforms.Set(ThemeUniforms[i], _theme[i].Value);
        _clock.Uniforms.Set("uNight", _night.Scalar);
        _clock.Uniforms.Set("uMoonPhase", MoonPhase(now));
    }

    /// <summary>Faza lunii în [0, 1): 0 = lună nouă, 0.25 = primul pătrar, 0.5 = lună plină, 0.75 = ultimul pătrar.</summary>
    private static float MoonPhase(DateTime time)
    {
        double days = (time.ToUniversalTime() - KnownNewMoon).TotalDays;
        double phase = days / SynodicMonth % 1.0;
        return (float)(phase < 0 ? phase + 1.0 : phase);
    }

    private static string MoonName(float phase) => ((int)MathF.Floor(phase * 8.0f + 0.5f) % 8) switch
    {
        0 => "lună nouă",
        1 => "semilună în creștere",
        2 => "primul pătrar",
        3 => "aproape plină (în creștere)",
        4 => "lună plină",
        5 => "descreștere după lună plină",
        6 => "ultimul pătrar",
        _ => "semilună în descreștere",
    };

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        DateTime now = Now;
        float phase = MoonPhase(now);
        yield return $"Ora ceasului   : {now:HH:mm:ss}   (pornit la {_start:HH:mm:ss}, +{_offset.To.X / 3600.0f:0} h cu T)";
        yield return $"Tema           : {(_isNight ? "noapte" : "zi")}   uNight = {_night.Scalar:0.##}";
        yield return $"Luna           : {MoonName(phase)}   faza = {phase:0.###}";
    }
}

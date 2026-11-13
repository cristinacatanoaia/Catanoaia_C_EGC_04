using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// TEMA: camera orbită. Privește mereu spre un punct (ținta) și se mișcă pe o sferă în jurul lui.
/// Poziția pe sferă este dată de distanță (raza), azimut (în jurul axei Y, ca yaw)
/// și elevație (deasupra planului orizontal, ca pitch).
/// </summary>
public class OrbitCamera : Camera
{
    // --- Starea camerei ---------------------------------------------------------

    /// <summary>Punctul spre care privește camera.</summary>
    public Vector3 Target { get; private set; }

    /// <summary>Distanța de la țintă la cameră (raza sferei).</summary>
    public float Distance { get; private set; }

    /// <summary>Azimutul, în grade: rotația în jurul axei Y.</summary>
    public float Azimuth { get; private set; }

    /// <summary>Elevația, în grade: unghiul deasupra planului orizontal. Limitat la ±MaxElevation.</summary>
    public float Elevation { get; private set; }

    // --- Parametri ----------------------------------------------------------------

    public const float MaxElevation = 89.0f;           // același motiv ca la pitch (secțiunea 5.3)
    public const float MinDistance = 1.5f;
    public const float MaxDistance = 40.0f;
    public float MouseSensitivity = 0.3f;              // grade pe pixel
    public float KeyRotateSpeed = 90.0f;               // grade pe secundă (săgețile)
    public float ZoomStep = 0.5f;                      // unități de lume pentru un pas al rotiței
    public float TargetSpeed = 3.0f;                   // bonus: W A S D mută ținta (unități pe secundă)

    private static readonly Vector3 WorldUp = Vector3.UnitY;
    private static readonly Vector3 StartTarget = new(0.0f, 1.0f, -2.0f);
    private const float StartDistance = 9.0f;
    private const float StartAzimuth = 90.0f;          // camera pe axa +Z față de țintă
    private const float StartElevation = 25.0f;

    public OrbitCamera()
    {
        Reset();
    }

    public override string Name => "orbită";

    /// <summary>Poziția = țintă + distanță · (cos el · cos az, sin el, cos el · sin az).</summary>
    public override Vector3 Position
    {
        get
        {
            float az = MathHelper.DegreesToRadians(Azimuth);
            float el = MathHelper.DegreesToRadians(Elevation);
            var offset = new Vector3(
                MathF.Cos(el) * MathF.Cos(az),
                MathF.Sin(el),
                MathF.Cos(el) * MathF.Sin(az));
            return Target + Distance * offset;
        }
    }

    /// <summary>Direcția privirii: de la cameră spre țintă.</summary>
    public override Vector3 Front => Vector3.Normalize(Target - Position);

    /// <summary>Matricea view: camera privește mereu ținta.</summary>
    public override Matrix4 ViewMatrix => Matrix4.LookAt(Position, Target, WorldUp);

    public override void Update(KeyboardState keyboard, MouseState mouse, Vector2 mouseDelta, float dt)
    {
        // --- 1. Rotația cu mouse-ul: doar cât timp butonul stânga este ținut apăsat ----------
        if (mouse.IsButtonDown(MouseButton.Left))
        {
            Azimuth += mouseDelta.X * MouseSensitivity;
            Elevation += mouseDelta.Y * MouseSensitivity;
        }

        // --- 2. Rotația cu săgețile ---------------------------------------------------------
        float step = KeyRotateSpeed * dt;
        if (keyboard.IsKeyDown(Keys.Left)) Azimuth += step;
        if (keyboard.IsKeyDown(Keys.Right)) Azimuth -= step;
        if (keyboard.IsKeyDown(Keys.Up)) Elevation += step;
        if (keyboard.IsKeyDown(Keys.Down)) Elevation -= step;

        Elevation = Math.Clamp(Elevation, -MaxElevation, MaxElevation);

        // --- 3. Rotița schimbă DISTANȚA (nu FOV-ul) -----------------------------------------
        float scroll = mouse.ScrollDelta.Y;
        if (scroll != 0.0f)
        {
            Distance = Math.Clamp(Distance - scroll * ZoomStep, MinDistance, MaxDistance);
        }

        // --- 4. Bonus: W A S D mută ținta în planul orizontal --------------------------------
        Vector3 front = Front;
        var forward = new Vector3(front.X, 0.0f, front.Z);
        if (forward.LengthSquared > 1e-8f)
        {
            forward = Vector3.Normalize(forward);
            Vector3 right = Vector3.Normalize(Vector3.Cross(forward, WorldUp));

            Vector3 move = Vector3.Zero;
            if (keyboard.IsKeyDown(Keys.W)) move += forward;
            if (keyboard.IsKeyDown(Keys.S)) move -= forward;
            if (keyboard.IsKeyDown(Keys.D)) move += right;
            if (keyboard.IsKeyDown(Keys.A)) move -= right;

            if (move.LengthSquared > 1e-8f)
            {
                Target += Vector3.Normalize(move) * TargetSpeed * dt;
            }
        }
    }

    /// <summary>
    /// Bonus (comutare FPS -> orbită fără "salt"): ținta devine punctul aflat la distanța
    /// <paramref name="distance"/> în fața camerei, iar unghiurile se calculează din vectorul
    /// unitate țintă -> cameră, o = -front: elevația = asin(o.y), azimutul = atan2(o.z, o.x).
    /// </summary>
    public void PlaceFromView(Vector3 eye, Vector3 front, float distance)
    {
        front = Vector3.Normalize(front);
        Distance = Math.Clamp(distance, MinDistance, MaxDistance);
        Target = eye + front * Distance;

        Vector3 o = -front;
        Elevation = Math.Clamp(MathHelper.RadiansToDegrees(MathF.Asin(Math.Clamp(o.Y, -1.0f, 1.0f))),
                               -MaxElevation, MaxElevation);
        Azimuth = MathHelper.RadiansToDegrees(MathF.Atan2(o.Z, o.X));
    }

    public override void Reset()
    {
        Target = StartTarget;
        Distance = StartDistance;
        Azimuth = StartAzimuth;
        Elevation = StartElevation;
        FieldOfView = 60.0f;
    }

    public override IEnumerable<string> Describe()
    {
        Vector3 p = Position;
        yield return $"Țintă          : ({Target.X,6:F2}, {Target.Y,6:F2}, {Target.Z,6:F2})";
        yield return $"Distanță       : {Distance,6:F2}";
        yield return $"Azimut / elev. : {NormalizeAngle(Azimuth),7:F1}° / {Elevation,6:F1}°";
        yield return $"Poziție        : ({p.X,6:F2}, {p.Y,6:F2}, {p.Z,6:F2})";
    }

    /// <summary>Aduce un unghi în intervalul (-180°, 180°] (doar pentru afișare).</summary>
    private static float NormalizeAngle(float degrees)
    {
        degrees %= 360.0f;
        if (degrees > 180.0f) degrees -= 360.0f;
        if (degrees <= -180.0f) degrees += 360.0f;
        return degrees;
    }
}

#version 330 core

// Tema, varianta A: un ceas analogic desenat in intregime pe un singur dreptunghi.
// Unghiurile acelor vin din C# (calculate din timpul de joc); shaderul doar le deseneaza.
// Toate marginile sunt netede: fiecare forma are o distanta cu semn (negativa in interior),
// transformata in acoperire cu smoothstep pe latimea unui pixel (fwidth).

in vec3 vColor;
in vec2 vUV;

uniform bool uShowUV;
uniform float uTime;           // timpul de joc: pulsatia gradatiilor luminoase noaptea

uniform float uHourAngle;      // unghiurile acelor, in radiani, de la ora 12, in sensul acelor
uniform float uMinuteAngle;
uniform float uSecondAngle;

uniform vec3 uFaceColor;       // culoarea cadranului      (tween zi <-> noapte)
uniform vec3 uInkColor;        // gradatiile, orarul, minutarul
uniform vec3 uAccentColor;     // secundarul
uniform vec3 uRimColor;        // rama
uniform float uNight;          // 0 = zi, 1 = noapte: gradatiile si acele devin luminoase

uniform float uMoonPhase;      // faza lunii: 0 = luna noua, 0.25 = primul patrar, 0.5 = luna plina
uniform int uShowMoon;         // 1 = fereastra cu faza lunii (bonus)

uniform float uRimWidth;       // grosimea ramei (Param)
uniform float uHandWidth;      // grosimea acelor (Param)

out vec4 FragColor;

const float PI = 3.14159265;
const float TAU = 6.2831853;

// Acoperirea unei forme cu distanta cu semn d: 1 in interior, 0 in exterior, tranzitie de ~1 pixel.
float fill(float d, float aa)
{
    return 1.0 - smoothstep(-aa, aa, d);
}

// Distanta de la p la segmentul [a, b] (Referinte, distante 2D).
float sdSegment(vec2 p, vec2 a, vec2 b)
{
    vec2 pa = p - a, ba = b - a;
    float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
    return length(pa - ba * h);
}

// Distanta cu semn la un dreptunghi centrat in origine, cu semilaturile h.
float sdBox(vec2 p, vec2 h)
{
    vec2 d = abs(p) - h;
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
}

// Directia unui ac cu unghiul a (masurat de la ora 12, in sensul acelor).
vec2 handDir(float a)
{
    return vec2(sin(a), cos(a));
}

// Un ac: segment de la -tail la +len pe directia unghiului, cu grosimea w (capete rotunjite).
float sdHand(vec2 p, float angle, float len, float tail, float w)
{
    vec2 dir = handDir(angle);
    return sdSegment(p, -dir * tail, dir * len) - w;
}

// Fereastra cu faza lunii; intoarce culoarea, iar in 'cover' acoperirea ferestrei.
vec3 moonWindow(vec2 p, vec3 base, float aa, out float cover)
{
    const vec2 center = vec2(0.0, -0.42);
    const float radius = 0.15;
    vec2 q = (p - center) / radius;     // in [-1, 1] pe discul ferestrei
    float aaq = aa / radius;
    float r = length(q);

    cover = fill(r - 1.0, aaq);

    // Cerul: albastru inchis, ceva mai deschis spre orizont.
    vec3 sky = mix(vec3(0.10, 0.14, 0.32), vec3(0.03, 0.04, 0.12), q.y * 0.5 + 0.5);

    // Discul lunii (putin mai mic decat fereastra). Terminatorul este o elipsa:
    // x = cos(2*pi*faza) * sqrt(1 - y^2). In crestere e luminata partea din dreapta, in descrestere cea din stanga.
    const float moonR = 0.72;
    vec2 m = q / moonR;
    float disc = fill(length(m) - 1.0, aaq / moonR);
    float half_ = sqrt(max(1.0 - m.y * m.y, 0.0));
    float xt = cos(TAU * uMoonPhase) * half_;
    float lit = uMoonPhase < 0.5
        ? smoothstep(-aaq * 2.0, aaq * 2.0, m.x - xt)
        : smoothstep(-aaq * 2.0, aaq * 2.0, -xt - m.x);

    // Cateva "mari" (pete) pe luna, ca sa nu fie un disc plat.
    float spots = fill(length(m - vec2(-0.25, 0.20)) - 0.22, aaq) * 0.5
                + fill(length(m - vec2(0.30, -0.25)) - 0.15, aaq) * 0.4;
    vec3 moonLit = mix(vec3(0.98, 0.95, 0.82), vec3(0.78, 0.76, 0.68), spots);
    vec3 moonDark = vec3(0.13, 0.15, 0.24);
    vec3 moon = mix(moonDark, moonLit, lit);

    vec3 color = mix(sky, moon, disc);

    // Rama subtire a ferestrei, in culoarea ramei ceasului.
    float bezel = fill(abs(r - 1.0) - 0.06, aaq);
    color = mix(color, uRimColor, bezel);

    return mix(base, color, cover);
}

void main()
{
    if (uShowUV)
    {
        FragColor = vec4(vUV, 0.0, 1.0);
        return;
    }

    // p in [-1, 1], centrul ceasului in origine; aa = latimea unui pixel in aceste unitati.
    vec2 p = vUV * 2.0 - 1.0;
    float aa = max(length(fwidth(p)), 1e-4);
    float r = length(p);

    const float R = 0.97;                 // raza exterioara a ramei
    float inner = R - uRimWidth;          // raza cadranului

    // --- Cadranul: o lumina usoara in centru ---------------------------------------------
    vec3 face = uFaceColor * (1.05 - 0.15 * r);
    vec3 color = face;

    // Stralucirea luminoasa (noaptea): pulseaza lent cu timpul de joc.
    float glow = uNight * (0.85 + 0.15 * sin(uTime * 2.0));
    vec3 luminous = vec3(0.55, 1.0, 0.75);
    vec3 ink = mix(uInkColor, luminous, glow * 0.8);

    // --- Gradatiile: 60, cele 12 ale orelor mai lungi si mai groase ------------------------
    // atan(p.x, p.y) = unghiul de la ora 12, in sensul acelor. Rotim p inapoi la cea mai apropiata
    // gradatie, ca sa o desenam ca pe un dreptunghi vertical.
    float a = atan(p.x, p.y);
    float step_ = TAU / 60.0;
    float index = floor(a / step_ + 0.5);
    float ra = -index * step_;
    vec2 q = vec2(p.x * cos(ra) - p.y * sin(ra), p.x * sin(ra) + p.y * cos(ra));
    bool isHour = abs(mod(index, 5.0)) < 0.5;
    float tickLen = isHour ? 0.13 : 0.06;
    float tickW = isHour ? 0.022 : 0.008;
    float tickOuter = inner - 0.035;
    float dTick = sdBox(q - vec2(0.0, tickOuter - tickLen * 0.5), vec2(tickW, tickLen * 0.5));
    color = mix(color, ink, fill(dTick, aa));

    // --- Fereastra cu faza lunii (bonus) --------------------------------------------------
    if (uShowMoon != 0)
    {
        float cover;
        color = moonWindow(p, color, aa, cover);
    }

    // --- Acele, cu o umbra moale dedesubt ---------------------------------------------------
    float hw = uHandWidth;
    float dHour = sdHand(p, uHourAngle, 0.48, 0.10, hw * 1.5);
    float dMinute = sdHand(p, uMinuteAngle, 0.72, 0.12, hw);
    float dSecond = sdHand(p, uSecondAngle, 0.82, 0.20, hw * 0.35);
    float dSecondTip = length(p - handDir(uSecondAngle) * 0.64) - hw * 1.2;   // contragreutatea secundarului
    dSecond = min(dSecond, dSecondTip);

    vec2 shadowOffset = vec2(0.015, -0.02);
    float dShadow = min(min(sdHand(p - shadowOffset, uHourAngle, 0.48, 0.10, hw * 1.5),
                            sdHand(p - shadowOffset, uMinuteAngle, 0.72, 0.12, hw)),
                        sdHand(p - shadowOffset, uSecondAngle, 0.82, 0.20, hw * 0.35));
    float shadow = 1.0 - smoothstep(-0.01, 0.03, dShadow);
    color *= 1.0 - 0.3 * shadow * (1.0 - uNight);

    // Noaptea orarul si minutarul au o dunga luminoasa la mijloc.
    vec3 handColor = uInkColor;
    color = mix(color, handColor, fill(dHour, aa));
    color = mix(color, luminous, fill(dHour + hw * 0.6, aa) * glow);
    color = mix(color, handColor, fill(dMinute, aa));
    color = mix(color, luminous, fill(dMinute + hw * 0.45, aa) * glow);
    color = mix(color, uAccentColor, fill(dSecond, aa));

    // Butucul din centru.
    color = mix(color, uAccentColor, fill(r - hw * 2.2, aa));
    color = mix(color, uRimColor, fill(r - hw * 0.9, aa));

    // --- Rama: un inel metalic, mai deschis sus, cu o muchie interioara inchisa -------------
    float rimShade = 0.75 + 0.35 * dot(normalize(p + 1e-5), vec2(-0.35, 0.94)) * smoothstep(inner, R, r);
    vec3 rim = uRimColor * rimShade;
    float rimMask = smoothstep(inner - aa, inner + aa, r);
    color = mix(color, rim, rimMask);
    float innerEdge = fill(abs(r - inner) - 0.006, aa);
    color = mix(color, uRimColor * 0.45, innerEdge);

    // --- In afara cadranului dreptunghiul este transparent (alfa 0) ------------------------
    float alpha = fill(r - R, aa);
    FragColor = vec4(color * vColor, alpha);
}

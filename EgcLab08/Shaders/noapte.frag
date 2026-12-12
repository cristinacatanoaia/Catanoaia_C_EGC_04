#version 330 core

// Tema, varianta A: scena de noapte. Iluminare Blinn-Phong pe FRAGMENT, in world space,
// cu trei feluri de lumina:
//   luna     = lumina DIRECTIONALA: aceeasi directie peste tot, fara atenuare, L = normalize(-uMoonDir);
//   felinare = LAMPS lumini PUNCTIFORME cu atenuare; pozitiile si intensitatile vin ca TABLOURI de uniforme;
//   lanterna = lumina SPOT legata de camera: con cu marginea neteda (smoothstep).
// Vertex shaderul este phong.vert (vWorldPos, vNormal = uNormalMatrix * aNormal, vBase).

in vec3 vWorldPos;
in vec3 vNormal;
in vec3 vBase;

uniform vec3 uViewPos;          // pozitia camerei (uniforma a cadrului)

// Materialul.
uniform float uKs;
uniform float uShininess;
uniform vec3 uEmission;         // bonus: lumina proprie (ferestrele aprinse); (0, 0, 0) la celelalte

// Lumina ambientala (indirecta, slaba si albastruie noaptea).
uniform vec3 uAmbient;

// Luna: lumina directionala.
uniform vec3 uMoonDir;          // directia IN CARE MERGE lumina (de la luna spre scena)
uniform vec3 uMoonColor;
uniform float uMoonStrength;

// Felinarele: lumini punctiforme, cu atenuare.
#define LAMPS 4
uniform vec3 uLampPos[LAMPS];
uniform float uLampPower[LAMPS];   // 0 = stins, 1 = aprins (Tween + palpaire, din C#)
uniform vec3 uLampColor;
uniform vec3 uLampAttenuation;     // (kc, kl, kq): 1 / (kc + kl d + kq d^2)

// Lanterna: lumina spot, din pozitia camerei spre tinta ei.
uniform vec3 uSpotPos;
uniform vec3 uSpotDir;
uniform vec3 uSpotColor;
uniform float uSpotPower;          // 0 = stinsa, 1 = aprinsa (Tween)
uniform float uSpotAngle;          // grade: jumatatea deschiderii conului (marginea exterioara)

out vec4 FragColor;

// Difuza + speculara (Blinn-Phong) pentru O lumina care vine din directia L (spre lumina),
// cu culoarea si intensitatea "light". Speculara foloseste doar culoarea luminii (plastic / piatra).
vec3 shade(vec3 N, vec3 V, vec3 L, vec3 light)
{
    float diffuse = max(dot(N, L), 0.0);
    float specular = 0.0;
    if (diffuse > 0.0)
    {
        vec3 H = normalize(L + V);
        specular = pow(max(dot(N, H), 0.0), uShininess);
    }
    return (diffuse * vBase + uKs * specular) * light;
}

void main()
{
    vec3 N = normalize(vNormal);                  // normala interpolata trebuie renormalizata
    vec3 V = normalize(uViewPos - vWorldPos);

    // Ambientala: nu depinde de nicio sursa.
    vec3 color = uAmbient * vBase;

    // 1. Luna: aceeasi directie in toate punctele, fara atenuare.
    color += shade(N, V, normalize(-uMoonDir), uMoonColor * uMoonStrength);

    // 2. Felinarele: bucla pe tablourile de uniforme (permisa in GLSL 3.30).
    for (int i = 0; i < LAMPS; i++)
    {
        vec3 toLamp = uLampPos[i] - vWorldPos;
        float d = length(toLamp);
        float att = 1.0 / (uLampAttenuation.x + uLampAttenuation.y * d + uLampAttenuation.z * d * d);
        color += shade(N, V, toLamp / d, uLampColor * uLampPower[i] * att);
    }

    // 3. Lanterna: ca o lumina punctiforma, dar doar in interiorul conului.
    //    dot(-L, directiaSpot) = cosinusul unghiului dintre axa conului si directia spre punct;
    //    smoothstep intre cos(exterior) si cos(interior) da marginea neteda.
    vec3 toSpot = uSpotPos - vWorldPos;
    float ds = length(toSpot);
    vec3 Ls = toSpot / ds;
    float cosTheta = dot(-Ls, normalize(uSpotDir));
    float outer = cos(radians(uSpotAngle));
    float inner = cos(radians(uSpotAngle * 0.7));
    float cone = smoothstep(outer, inner, cosTheta);
    float spotAtt = 1.0 / (1.0 + 0.004 * ds * ds);
    color += shade(N, V, Ls, uSpotColor * uSpotPower * cone * spotAtt);

    // Bonus: emisia (ferestrele luminate) nu depinde de nicio lumina.
    color += uEmission;

    FragColor = vec4(color, 1.0);
}

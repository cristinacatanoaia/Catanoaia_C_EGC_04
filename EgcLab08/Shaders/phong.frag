#version 330 core

// Iluminarea PHONG: aceeasi formula ca in lit.vert, calculata pentru fiecare FRAGMENT,
// cu normala interpolata (sectiunea 5.2).

in vec3 vWorldPos;
in vec3 vNormal;
in vec3 vBase;

uniform vec3 uLightPos;
uniform vec3 uLightColor;
uniform vec3 uViewPos;
uniform vec3 uAttenuation;   // P6*: (kc, kl, kq); (1, 0, 0) = fara atenuare (tasta G)
uniform bool uBlinn;         // P6*: Blinn-Phong in loc de Phong (tasta B)

uniform float uKa;
uniform float uKd;
uniform float uKs;
uniform float uShininess;

out vec4 FragColor;

void main()
{
    // TODO 8.4: modelul Phong pe fragment (ambientala + difuza + speculara)
    //   La fel ca in lit.vert (TODO 8.1 si 8.3), cu trei diferente:
    //   - pozitia este vWorldPos, culoarea proprie vBase;
    //   - normala vine interpolata: N = normalize(vNormal) (de ce? sectiunea 5.2);
    //   - rezultatul merge direct in FragColor.
    // [REZOLVAT] TODO 8.4
    vec3 N = normalize(vNormal);
    // Intrebare P4:
    // Interpolarea liniara a doua normale unitare da un vector mai scurt decat 1 in interiorul fetei.
    // Fara normalize, dot(N,L) si dot(R,V) scad spre mijlocul fetelor: lumina e mai slaba acolo,
    // pata speculara se micsoreaza sau se deformeaza (pow amplifica efectul) si fetele se vad din nou.
    // La 8x4 normalele vecine difera mult, deci efectul e foarte vizibil.
    vec3 L = normalize(uLightPos - vWorldPos);
    vec3 V = normalize(uViewPos - vWorldPos);
    float diffuse = max(dot(N, L), 0.0);

    // [REZOLVAT] TODO 8.6* (a): Blinn-Phong cu vectorul H
    float specular = 0.0;
    if (diffuse > 0.0)
    {
        if (uBlinn)
        {
            vec3 H = normalize(L + V);
            specular = pow(max(dot(N, H), 0.0), 4.0 * uShininess);
        }
        else
        {
            vec3 R = reflect(-L, N);
            specular = pow(max(dot(R, V), 0.0), uShininess);
        }
    }

    // [REZOLVAT] TODO 8.6* (b): atenuarea, doar pentru difuza si speculara
    float d = length(uLightPos - vWorldPos);
    float att = 1.0 / (uAttenuation.x + uAttenuation.y * d + uAttenuation.z * d * d);
    // Intrebare P6*:
    // Ambientala aproximeaza lumina indirecta, venita din toate directiile, nu direct de la lampa.
    // Deci nu depinde de distanta pana la sursa. In plus, pastreaza vizibile obiectele departate,
    // care altfel ar deveni complet negre.

    vec3 color = uKa * vBase
               + att * (uKd * diffuse * vBase * uLightColor
                      + uKs * specular * uLightColor);

    FragColor = vec4(color, 1.0);
}

#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// GLSL version of PS in Pad.hlsl for the Android app and the overlay. Keep both in sync. The comments are in Pad.hlsl.
precision highp float;
precision highp int;
precision highp sampler2D;

uniform mat4 World;
uniform vec4 Eye, Lightbar, Accent, Touch0, Touch1, Misc, PlayerLeds, PlayerLed5, Button, Shell, Center, Keys, Ink, Second, Sticks, LampFrom, LampColor, RightColor, LeftColor;
uniform sampler2D ColorMap, NormalMap, RoughMap, LabelMap;

centroid in vec3 vWorld, vNormal, vLocal;
centroid in vec4 vTangent;
centroid in vec2 vUv;
centroid in float vAo;
out vec4 result;

float sat(float x) { return clamp(x, 0.0, 1.0); }
// smoothstep of GLSL is undefined when a > b.
float ss(float a, float b, float x) { float t = sat((x - a) / (b - a)); return t * t * (3.0 - 2.0 * t); }
float luma(vec3 c) { return dot(c, vec3(0.3, 0.6, 0.1)); }
float cover(float d) { return sat(0.5 - d / max(fwidth(d), 1e-5)); }

float segment(vec2 p, vec2 a, vec2 b)
{
    vec2 d = b - a;
    return length(p - a - d * sat(dot(p - a, d) / dot(d, d)));
}

float symbol(int part, vec2 p)
{
    if (part == 3) return abs(length(p) - 0.57);
    p.x = abs(p.x);
    if (part == 2) return segment(vec2(p.x, abs(p.y)), vec2(0.0), vec2(0.42));
    if (part == 4) return abs(max(p.x, abs(p.y)) - 0.48);
    if (part == 6)
    {
        bool isInside = p.y > 0.515 && dot(p, vec2(0.749, 0.662)) < 0.438;
        return isInside ? 0.0 : min(segment(p, vec2(0.0, 0.662), vec2(0.13, 0.515)), segment(p, vec2(0.0, 0.515), vec2(0.13, 0.515)));
    }

    return min(segment(p, vec2(0.0, 0.60), vec2(0.56, -0.36)), segment(p, vec2(0.0, -0.36), vec2(0.56, -0.36)));
}

vec3 lamp(float x, float at, float on)
{
    float d = x - at;
    return on * (vec3(1.0, 0.97, 1.0) * 1.9 * exp(-d * d * 45.0) + vec3(0.36, 0.32, 1.0) * 0.7 * exp(-d * d * 1.3));
}

vec3 playerGlow(float x)
{
    return lamp(x, -1.12, PlayerLeds.x) + lamp(x, -0.373, PlayerLeds.y) + lamp(x, 0.0, PlayerLeds.z) + lamp(x, 0.373, PlayerLeds.w) + lamp(x, 1.12, PlayerLed5.x);
}

const vec2 LabelSize = vec2(5.0, 1.953);
const float LabelTop = 1.86;

float labelAt(vec2 p)
{
    vec2 uv = vec2(p.x / LabelSize.x + 0.5, (LabelTop - p.y) / LabelSize.y);
    float inside = all(greaterThan(uv, vec2(0.0))) && all(lessThan(uv, vec2(1.0))) ? 1.0 : 0.0;
    return texture(LabelMap, uv).r * inside;
}

const int Gloss = 1, Metallic = 2, Chameleon = 3, Chrome = 4, Fade = 5;

int finish() { return int(Second.a + 0.5); }

vec3 inkOn(vec3 shell)
{
    bool isMetal = finish() >= Metallic && finish() <= Chrome;
    float light = luma(Shell.rgb);
    if (isMetal) return min(Shell.r, min(Shell.g, Shell.b)) < 0.3 && light < 0.35 ? vec3(0.6, 0.68, 0.7) : shell * 0.3;
    return light > 0.1 ? shell * mix(0.36, 0.58, ss(0.1, 0.4, light)) : vec3(0.13);
}

vec3 paint(vec3 picture, vec3 shell)
{
    float l = luma(picture);
    return mix(Center.rgb * min(l / 0.022, 2.0), shell * (l / 0.75), ss(0.08, 0.35, l));
}

bool isRetro() { return Ink.a < 0.5; }

vec3 symbolInk(int part)
{
    if (!isRetro()) return Ink.rgb;
    if (part == 2) return vec3(0.12, 0.50, 1.45);
    if (part == 3) return vec3(1.50, 0.12, 0.25);
    return part == 4 ? vec3(1.35, 0.52, 1.15) : vec3(0.02, 0.95, 0.65);
}

vec3 sign30(vec3 p)
{
    float raised = ss(0.045, 0.075, p.z - (2.044 + 0.258 * p.y));
    bool isP = p.y > 0.066 && p.x > -0.14 || p.x > -0.14 && p.x < 0.045;
    vec3 teal = vec3(0.005, 0.45, 0.34), yellow = vec3(1.05, 0.47, 0.01);
    vec3 left = mix(yellow, teal, cover(-p.y));
    vec3 right = mix(vec3(0.009, 0.15, 0.62), teal, cover(p.y - max(0.12 - p.x, -0.045)));
    right = mix(right, yellow, cover(p.y + 0.2));
    return mix(vec3(0.004), isP ? vec3(1.05, 0.005, 0.012) : p.x < 0.0 ? left : right, raised);
}

vec3 keyLight() { return normalize(LampFrom.xyz); }
vec3 mirrored() { return LampColor.rgb / vec3(1.0, 0.985, 0.96); }

vec3 studio(vec3 d, float rough)
{
    float s = mix(0.03, 0.55, rough);
    vec3 c = mix(vec3(0.07, 0.072, 0.08), vec3(0.34, 0.34, 0.375), ss(-1.0, 1.0, d.y * 0.7 + d.z * 0.5)) * LampFrom.a;
    c += 2.5 * mirrored() * ss(0.88 - s, 0.88 + s * 0.35, dot(d, normalize(LampFrom.xyz + vec3(0.13, 0.18, -0.17)))) / (1.0 + 2.0 * s);
    c += RightColor.rgb * ss(0.86 - s, 0.86 + s * 0.4, dot(d, normalize(vec3(0.95, 0.12, 0.25)))) / (1.0 + 2.0 * s);
    c += LeftColor.rgb * ss(0.86 - s, 0.86 + s * 0.4, dot(d, normalize(vec3(-0.95, -0.1, 0.2)))) / (1.0 + 2.0 * s);
    return c;
}

vec3 diffuse(vec3 n)
{
    vec3 c = mix(vec3(0.10, 0.10, 0.112), vec3(0.31, 0.317, 0.335), sat(n.y * 0.35 + n.z * 0.4 + 0.3)) * LampFrom.a;
    c += LampColor.rgb * pow(sat(dot(n, keyLight()) * 0.9 + 0.1), 1.5);
    c += LeftColor.rgb * LeftColor.a * sat(dot(n, normalize(vec3(-0.8, 0.05, 0.55))));
    return c + RightColor.rgb * RightColor.a * sat(dot(n, normalize(vec3(0.8, 0.05, 0.55))));
}

vec3 highlight(float rough, vec3 n, vec3 v)
{
    float a = max(rough * rough, 0.05), nh = sat(dot(n, normalize(keyLight() + v))), nl = sat(dot(n, keyLight()));
    float q = nh * nh * (a * a - 1.0) + 1.0;
    return mirrored() * a * a / (3.14159 * q * q) * 0.25 / max(mix(nl * sat(dot(n, v)), 1.0, a * 0.5), 0.05) * nl;
}

float fresnel(float rough, vec3 n, vec3 v)
{
    float f0 = 0.04;
    return (f0 + (max(1.0 - rough, f0) - f0) * pow(1.0 - sat(dot(n, v)), 5.0)) * ss(-0.25, 0.05, dot(n, v));
}

vec3 shade(vec3 albedo, float rough, vec3 n, vec3 v, float ao)
{
    float open = mix(ao * ao, ao, 0.35);
    return albedo * diffuse(n) * open + (studio(reflect(-v, n), rough) * fresnel(rough, n, v) * mix(1.0, 0.75, rough) + highlight(rough, n, v) * 0.044) * mix(open * open, 1.0, 0.08);
}

vec3 shellHere(vec3 n, vec3 v, vec3 p)
{
    if (finish() == Fade) return mix(Second.rgb, Shell.rgb, ss(-3.4, 3.4, p.y));
    if (finish() == Chameleon)
    {
        float turned = 1.0 - ss(0.5, 0.95, dot(n, v)) + 0.3 * ss(0.45, 0.1, dot(n, v));
        vec3 mixed = max(mix(sqrt(Shell.rgb), sqrt(Second.rgb), turned), 0.0);
        return mixed * mixed;
    }

    return Shell.rgb;
}

vec3 room(vec3 d, float blur)
{
    vec3 z = normalize(LampFrom.xyz + vec3(0.13, 0.18, -0.17)), x = normalize(vec3(z.z + 1e-3, 0.0, -z.x)), y = cross(z, x);
    vec2 q = vec2(dot(d, x), dot(d, y)) / max(dot(d, z), 0.05);
    float wide = 0.55 * blur;
    vec2 off = abs(q) - vec2(0.78, 0.36);
    float window = ss(0.05 + wide, -0.03 - wide, off.x) * ss(0.05 + wide, -0.03 - wide, off.y);
    window *= step(0.05, dot(d, z)) * (1.0 + 0.45 * q.x - 0.5 * q.y);
    return studio(d, 0.35 + 0.2 * blur) * 0.55 + 3.4 * mirrored() * window * mix(1.0, 0.45, blur);
}

vec3 mirror(vec3 d, float blur)
{
    float up = d.y + 0.42;
    float wide = mix(0.05, 0.5, blur);
    vec3 ground = mix(vec3(0.30, 0.29, 0.28), vec3(mix(0.03, 0.12, blur)), ss(-0.75, 0.0, up));
    vec3 sky = mix(vec3(1.25, 1.27, 1.3) * mix(1.0, 0.7, blur), vec3(0.22, 0.25, 0.32), ss(0.0, 0.9, up));
    return mix(ground, sky, ss(-wide, wide, up)) * mix(vec3(LampFrom.a), mirrored(), 0.6) + studio(d, mix(0.06, 0.4, blur)) * 0.35 + room(d, blur) * 0.3;
}

// Matrices are stored by rows as in HLSL, so the vector is on the left.
vec3 sand(vec3 p, float size) { return p * mat3(0.36, 0.48, -0.8, -0.8, 0.6, 0.0, 0.48, 0.64, 0.6) * size; }

float sandFades(vec3 q) { return sat(1.6 - length(fwidth(q)) * 0.4); }

vec3 random(vec3 cell)
{
    cell = fract(cell * vec3(0.1031, 0.1030, 0.0973));
    cell += dot(cell, cell.yxz + 33.33);
    return fract((cell.xxy + cell.yxx) * cell.zyx);
}

float flakes(vec3 p)
{
    vec3 q = sand(p, 55.0);
    return (random(floor(q)).x - 0.5) * sandFades(q);
}

vec3 glitter(vec3 p, vec3 n, vec3 v, float size)
{
    vec3 q = sand(p, size), lean = random(floor(q));
    vec3 d = reflect(-v, normalize(n + mat3(World) * (lean - 0.5) * 0.75));
    vec3 lamps = mirrored() * pow(sat(dot(d, keyLight())), 70.0);
    lamps += RightColor.rgb * pow(sat(dot(d, normalize(vec3(0.95, 0.12, 0.25)))), 40.0);
    lamps += LeftColor.rgb * pow(sat(dot(d, normalize(vec3(-0.95, -0.1, 0.2)))), 40.0);
    return lamps * ss(0.62, 0.3, length(fract(q) - 0.5)) * sandFades(q);
}

float behind(float z) { return ss(0.15, -0.25, z); }

float blurOfFinish() { return finish() == Chrome ? 0.25 : finish() == Gloss ? 0.3 : 1.0; }

float grainOfPaint(float x, float z)
{
    float hidden = finish() == Chrome ? 0.22 : finish() == Gloss ? 0.4 : 1.0;
    return mix(0.7, mix(0.9, 1.6, ss(2.6, 3.8, abs(x))), behind(z)) * hidden;
}

vec3 calm(vec3 c)
{
    const float from = 0.55, space = 0.6;
    float light = max(luma(c), 1e-4), over = max(light - from, 0.0);
    return c * (min(light, from) + space * (1.0 - exp(-over / space))) / light;
}

vec3 lacquer(vec3 color, vec3 n, vec3 v, float ao, vec3 p, float blur)
{
    vec3 d = reflect(-v, n);
    float open = mix(ao * ao, ao, 0.35), shine = mix(open * open, 1.0, 0.08);
    float faces = sat(dot(n, v));
    if (finish() == Chrome) return calm(mix(color, vec3(1.0), 0.5 * pow(1.0 - faces, 5.0)) * mirror(d, blur) * mix(shine, 1.0, 0.35));

    float metal = finish() == Metallic ? 0.72 : finish() == Chameleon ? 0.62 : 0.0;
    color = pow(max(color, 1e-4), vec3(1.0 + 0.15 * (1.0 - faces)));
    vec3 coat = color * diffuse(n) * open * (1.0 - metal) + color * (studio(d, 0.42) * 1.6 + 0.12 * LampFrom.a + highlight(0.42, n, v) * 1.1) * metal * shine;
    if (metal > 0.0) coat *= mix(0.88, 1.05, ss(0.2, 0.95, faces));
    if (finish() == Metallic)
    {
        coat *= 1.0 + 0.35 * flakes(p);
        coat += mix(color, vec3(1.0), 0.35) * (glitter(p, n, v, 48.0) * 0.5 + glitter(p + 7.0, n, v, 26.0) * 0.25) * metal * shine;
    }

    return calm(coat + (room(d, blur) * fresnel(mix(0.1, 0.45, blur), n, v) + highlight(mix(0.2, 0.4, blur), n, v) * 0.05) * shine);
}
vec3 toneMap(vec3 c)
{
    c = c * (1.0 + c * 0.12) / (1.0 + c * 0.30);
    return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
}

// Back to model space.
vec3 toPad(vec3 v) { return v * mat3(World); }

vec2 outwardOf(int part)
{
    vec2 d = Button.xy - vec2(-4.98, 2.21);
    if (part != 6) return vec2(0.0, 1.0);
    return abs(d.x) > abs(d.y) ? vec2(sign(d.x), 0.0) : vec2(0.0, sign(d.y));
}

vec2 turn(vec2 p, vec2 up) { return vec2(p.x * up.y - p.y * up.x, dot(p, up)); }

vec3 plate(int part, vec2 outward)
{
    if (part == 6 && outward.x != 0.0) return outward.x > 0.0 ? vec3(-0.029, 0.014, 2.41) : vec3(0.027, -0.152, 2.335);
    if (part == 6) return outward.y > 0.0 ? vec3(0.034, -0.054, 2.39) : vec3(-0.039, -0.114, 2.34);
    if (part == 2) return vec3(-0.042, 0.175, 2.314);
    if (part == 3) return vec3(-0.272, 0.0, 2.286);
    return part == 4 ? vec3(0.0, 0.024, 2.442) : vec3(-0.042, -0.089, 2.394);
}

float overPlate(vec3 place, vec3 p) { return p.z - place.z - dot(place.xy, p.xy); }

const vec3 Edges[4] = vec3[4](vec3(1.0, 0.0, 0.45), vec3(0.0, 1.0, 0.55), vec3(0.8, 0.6, 0.6), vec3(0.654, -0.757, 0.43));

float toWall(int part, vec2 p, vec2 way, out vec2 facing)
{
    if (part != 6)
    {
        const float wall = 0.49;
        float a = max(dot(way, way), 1e-5), h = dot(p, way);
        float t = (sqrt(max(h * h - a * min(dot(p, p) - wall * wall, 0.0), 0.0)) - h) / a;
        facing = normalize(p + way * t);
        return t;
    }

    float nearest = 100.0;
    facing = vec2(0.0, 1.0);
    for (int i = 0; i < 8; i++)
    {
        vec3 edge = Edges[i & 3] * vec3(i < 4 ? 1.0 : -1.0, 1.0, 1.0);
        float toward = dot(way, edge.xy), t = max(edge.z - dot(p, edge.xy), 0.0) / max(toward, 1e-5);
        if (toward > 0.0 && t < nearest)
        {
            nearest = t;
            facing = edge.xy;
        }
    }

    return nearest;
}

vec3 throughPlastic(int part, vec3 place, vec3 from, vec3 way)
{
    const float thick = 0.18;
    vec2 p = from.xy;
    float height = overPlate(place, from), fall = dot(place.xy, way.xy) - way.z, light = 1.0;
    if (fall < 0.0) height = 2.0 * thick - height;
    float left = max(height, 0.0) / max(abs(fall), 0.12);
    for (int i = 0; i < 5; i++)
    {
        vec2 facing;
        float t = toWall(part, p, way.xy, facing);
        p += way.xy * min(t, left);
        left -= t;
        if (left <= 0.0) break;
        way.xy = reflect(way.xy, facing);
        light *= 0.9;
    }

    return vec3(p, light);
}

vec3 clearButton(int part, float press, vec3 n, vec3 v)
{
    vec2 outward = outwardOf(part), back = vec2(-outward.x, outward.y);
    vec3 place = plate(part, outward), m = toPad(n);
    vec3 way = refract(-toPad(v), m, 1.0 / 1.08);
    vec3 from = vec3(turn(vLocal.xy - Button.xy, outward), vLocal.z);
    vec3 seen = throughPlastic(part, place, from, vec3(turn(way.xy, outward), way.z));
    vec2 e = seen.xy / (part == 6 ? 0.5 : Button.w);
    float line = symbol(part, e) - 0.045;
    float ink = seen.z < 1.0 ? 0.0 : sat(0.5 - line / clamp(fwidth(line), 1e-5, 0.06));
    vec3 color = mix(Keys.rgb * mix(1.0, 0.72, ss(0.55, 1.0, length(e - vec2(-0.06, -0.12)))), part == 6 ? Ink.rgb : symbolInk(part), ink);
    color = mix(color, mix(Accent.rgb, vec3(1.0), ink), press);
    vec3 up = normalize(vec3(turn(-place.xy, back), 1.0));
    vec3 below = color * diffuse(mat3(World) * up) * seen.z + Accent.rgb * press * 0.3 * (1.0 - ink);
    below += studio(reflect(-v, n), 0.15) * fresnel(0.1, n, v);

    vec2 lampAt = normalize(vec2(-0.35, 0.94)), d = (vLocal.xy - Button.xy) / Button.w;
    float bevel, inner, rim, lit;
    if (part == 6)
    {
        float slope = length(m.xy);
        bevel = ss(0.12, 0.5, slope);
        inner = ss(0.08, 0.3, slope) * ss(0.7, 0.4, slope);
        rim = ss(1.0, 0.8, slope);
        lit = dot(m.xy / max(slope, 1e-4), lampAt);
    }
    else
    {
        float r = length(d), w = fwidth(r);
        bevel = ss(0.85 - w, 0.89 + w, r);
        inner = ss(0.035 + w, 0.0, abs(r - 0.86));
        rim = ss(1.02, 0.90, r);
        lit = dot(d / max(r, 1e-4), lampAt);
    }

    float dark = bevel * (0.06 + 0.30 * ss(-0.1, 0.9, lit)) + inner * 0.22 * ss(0.3, -0.6, lit);
    float light = bevel * 0.55 * ss(0.15, 0.95, -lit) * rim;
    light += inner * 0.30 * ss(-0.2, 0.8, lit);
    if (part != 6)
    {
        light += 0.75 * ss(0.10, 0.02, length(d - vec2(0.52, -0.74)));
        light += 0.60 * ss(0.075, 0.015, length(d - vec2(-0.60, 0.66)));
    }

    float sheen = 0.07 * (1.0 - bevel) * ss(-0.10, 0.12, d.y - d.x * 0.35 - 0.12 + reflect(-v, n).y * 0.4);
    light += sheen + 0.35 * pow(1.0 - sat(dot(n, v)), 4.0) * (1.0 - bevel);
    light = min(light, 1.0);
    vec3 clear = min(light + toneMap(below) * (1.0 - max(sat(dark), light * 0.8)), 1.0);

    vec3 foot = toneMap(shade(mix(Keys.rgb, Accent.rgb, press), 0.35, n, v, 0.85));
    return mix(clear, foot, ss(0.004, -0.004, overPlate(place, from)));
}

vec3 socket(vec3 n, vec3 v)
{
    if (vUv.x < 0.5) return shade(shellHere(n, v, vLocal), 0.5, n, v, vAo);
    if (vUv.x > 1.5 && vUv.x < 2.5) return shade(vec3(0.012), 0.5, n, v, vAo);
    vec3 metal = vUv.x < 1.5 ? vec3(0.60, 0.61, 0.64) : vec3(0.95, 0.62, 0.20);
    return metal * (mirror(reflect(-v, n), 0.6) * 0.8 + 0.12 * LampFrom.a) * mix(vAo, 1.0, 0.12);
}

vec3 nap(vec3 p, float size)
{
    vec3 q = sand(p, size), cell = floor(q), way = q - cell;
    way = way * way * (3.0 - 2.0 * way);
    vec3 sum = vec3(0.0);
    for (int i = 0; i < 8; i++)
    {
        vec3 corner = vec3(i & 1, i >> 1 & 1, i >> 2), near = 1.0 - abs(corner - way);
        sum += near.x * near.y * near.z * random(cell + corner);
    }

    return (sum - 0.5) * sandFades(q);
}

vec3 hat(vec3 n, vec3 v)
{
    float edge = 1.0 - sat(dot(n, v));
    if (vUv.x > 0.5) return (0.92 * diffuse(n) + 0.16 * edge * edge * LampFrom.a) * vAo;

    vec3 spots = nap(vLocal, 10.0) * 0.3 + nap(vLocal, 24.0);
    n = normalize(n + mat3(World) * spots * 0.55);
    vec3 cloth = vec3(0.40, 0.014, 0.022) * (1.0 + 0.3 * spots.x) * diffuse(n);
    return (cloth + vec3(0.34, 0.045, 0.05) * edge * edge * (1.0 + spots.y) * LampFrom.a) * vAo;
}

void main()
{
    int part = int(Misc.x + 0.5);
    float press = Accent.a;
    if (part == 15) { result = vec4(0.045, 0.045, 0.05, 1.0); return; }

    vec3 v = normalize(Eye.xyz - vWorld);
    vec3 n = normalize(vNormal), even = n;
    if (part == 16) { result = vec4(toneMap(socket(n, v)), 1.0); return; }
    if (part == 17) { result = vec4(toneMap(hat(n, v)), 1.0); return; }
    if (part >= 2 && part <= 6) { result = vec4(clearButton(part, press, n, v), 1.0); return; }
    vec3 t = normalize(vTangent.xyz - n * dot(n, vTangent.xyz));
    vec2 bump = texture(NormalMap, vUv).xy * 2.0 - 1.0 - 1.0 / 255.0;
    if (part == 0 || part == 13) bump *= 0.6;
    vec3 picture = texture(ColorMap, vUv).rgb;
    bool isPainted = part != 1 && !(isRetro() && (part == 11 || part == 12));
    bool isShell = isPainted && finish() > 0 && (part == 0 || part >= 11 && part <= 13);
    float coat = isShell ? ss(0.08, 0.35, luma(picture)) : 0.0;
    float back = toPad(n).z;
    bump *= mix(1.0, grainOfPaint(vLocal.x, back), coat);
    n = normalize(t * bump.x + cross(n, t) * vTangent.w * bump.y + n * sqrt(sat(1.0 - dot(bump, bump))));

    vec3 shell = finish() > 0 && (part == 7 || part == 8) ? Keys.rgb : shellHere(even, v, vLocal);
    vec3 albedo = isPainted ? paint(picture, shell) : part == 1 ? picture * vec3(0.66, 0.68, 0.8) : picture;
    if (part == 1 && Sticks.a > 0.0) albedo = Sticks.rgb * min(luma(picture) / 0.022, 2.0);
    float rough = clamp(texture(RoughMap, vUv).r, 0.08, 1.0);
    vec3 change = fwidth(n);
    rough = sqrt(rough * rough + min(dot(change, change), 0.35));
    vec3 glow = vec3(0.0);
    vec2 b = vLocal.xy;

    if (part == 14)
    {
        float low = ss(2.0, 1.75, b.y);
        albedo = vec3(mix(0.05, 0.13, low));
        rough = 0.35;
        // The light sources are at the sides, so the light fades towards the middle of the top edge.
        float top = exp(-max(2.95 - abs(b.x), 0.0) * 1.6);
        float side = mix(ss(2.3, 2.9, abs(b.x)), top, ss(3.0, 4.2, b.y)) * ss(1.5, 2.2, b.y);
        glow = Lightbar.rgb * (side * 1.6 + 0.004) + playerGlow(b.x) * low * mix(0.55, 1.0, ss(0.13, 0.02, abs(b.y - 1.55))) + Accent.rgb * press * 0.8;
    }
    else if (part == 13)
    {
        albedo = mix(albedo, Accent.rgb, press * 0.75);
        for (int f = 0; f < 2; f++)
        {
            vec4 touch = f == 0 ? Touch0 : Touch1;
            if (touch.z < 0.5) continue;
            float r = length(b - touch.xy);
            albedo = mix(albedo, Accent.rgb, cover(r - 0.22));
            glow += Accent.rgb * (exp(-r * r * 6.0) * 0.45 + cover(abs(r - 0.34) - 0.02) * 0.6);
        }
    }
    else if (part != 0)
    {
        if (part == 9 && isRetro()) albedo = sign30(vLocal);
        albedo = mix(albedo, Accent.rgb, press);
        glow = Accent.rgb * press * 0.3;
        if (part == 10) glow += vec3(1.0, 0.36, 0.03) * Misc.z * 1.3;
    }
    else
    {
        if (b.y < -1.4 && abs(b.x) < 0.85 && vLocal.z > 0.2 && vLocal.z < 0.82)
        {
            vec2 pin = vec2(abs(abs(b.x) - 0.533) - 0.124, vLocal.z - 0.478);
            float edge = length(vec2(pin.x, max(abs(pin.y) - 0.07, 0.0))) - 0.08;
            float gold = cover(edge);
            albedo = mix(albedo, vec3(0.95, 0.62, 0.20) * mix(1.0, 0.45, ss(-0.03, 0.0, edge)), gold);
            rough = mix(rough, 0.4, gold);
            glow = vec3(0.16, 0.10, 0.03) * gold;
        }

        float label = vLocal.z < 0.0 && toPad(normalize(vNormal)).z < -0.3 ? labelAt(vec2(-b.x, b.y)) : 0.0;
        if (abs(b.x) < 0.95 && b.y > 4.35 && vLocal.z > 0.0 && vLocal.z < 0.55) label = ss(0.65, 0.4, luma(picture));
        albedo = mix(albedo, inkOn(albedo), label);
        coat *= 1.0 - label;

        if (vLocal.z > 0.0) glow += Accent.rgb * press * 0.7 * ss(0.3, 0.0, length(max(abs(b - vec2(0.0, 1.08)) - vec2(0.6, 0.12), 0.0)));
        if (vLocal.z > 0.0) glow += playerGlow(b.x) * 0.035 * exp(-max(1.46 - b.y, 0.0) * 9.0) * step(b.y, 1.6);

        float gap = min(min(length(b - vec2(4.98, 3.385)), length(b - vec2(3.81, 2.205))), min(length(b - vec2(4.98, 1.03)), length(b - vec2(6.155, 2.21))));
        vec2 print = vec2(abs(b.x) - 3.85, b.y - 4.6);
        float l = luma(picture);
        if (max(abs(print.x), abs(print.y)) < 0.45 && vLocal.z > 0.0) albedo = mix(albedo, isRetro() ? Shell.rgb * 0.12 : Ink.rgb, ss(0.55, 0.25, l));
        if (abs(b.x) < 0.35 && b.y < -0.3 && b.y > -1.3 && vLocal.z > 0.0) albedo = mix(albedo, vec3(0.35), ss(0.05, 0.35, l));
        if (vLocal.z > 0.0) albedo *= 1.0 - 0.38 * ss(0.68, 0.48, gap);
    }

    // Direct3D and OpenGL use opposite winding orders.
    if (!gl_FrontFacing) { result = vec4(toneMap(albedo * 0.2), 1.0); return; }
    float black = part == 1 ? 1.0 : part == 0 && !isRetro() ? 1.0 - ss(0.08, 0.35, luma(picture)) : 0.0;
    black *= clamp(1.2 - 6.0 * luma(albedo), 0.0, 1.0);
    vec3 lit = shade(albedo, rough * mix(1.0, 0.88, black), n, v, vAo) * mix(1.0, mix(0.3, 1.12, ss(-0.6, 0.45, n.y)), black);
    if (coat > 0.0) lit = mix(lit, lacquer(albedo, n, v, vAo, vLocal, mix(0.7, 1.0, behind(back)) * blurOfFinish()), coat);
    result = vec4(toneMap(lit + glow), 1.0);
}

#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// The hammer, HammerPS in Pad.hlsl. The constants are documented in Hammer.cs. The shape is a distance function, along
// which every pixel follows its ray. Lengths are relative to the height of the head: the middle of its face is the
// origin, the head points along y and the handle along x.
precision highp float;

uniform vec4 Size, Place, Swing, Before;
in vec2 vAt; // in pixels, from the top left corner
out vec4 result;

float sat(float v) { return clamp(v, 0.0, 1.0); }
vec3 sat(vec3 v) { return clamp(v, 0.0, 1.0); }
float ss(float a, float b, float x) { float t = sat((x - a) / (b - a)); return t * t * (3.0 - 2.0 * t); }
// Distance of the camera, relative to Place.z.
const float HammerEye = 2.2 * 1.5;
const float HammerYaw = 0.62, HammerPitch = 0.24;
// The end of the handle and the pivot.
const vec2 Grip = vec2(2.25, 0.6);
// Glow of the metal below.
const vec3 HotGlow = vec3(0.1, 0.5, 2.2);
// Current angle.
float Swung;

vec2 Turned(vec2 p, float angle)
{
    float c = cos(angle), s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

vec3 ToHammer(vec3 d, vec2 pivot)
{
    d.yz = Turned(d.yz, -HammerPitch);
    d.xz = Turned(d.xz, -HammerYaw);
    d.xy = Turned(d.xy - pivot, Swung) + pivot;
    return d;
}

vec3 FromHammer(vec3 d)
{
    d.xy = Turned(d.xy, -Swung);
    d.xz = Turned(d.xz, HammerYaw);
    d.yz = Turned(d.yz, HammerPitch);
    return d;
}

float Rounded(vec2 q, float r) { return min(max(q.x, q.y) + r, 0.0) + length(max(q + r, 0.0)) - r; }

// A steel block with chamfered edges: the face, a neck, the cheeks around the handle and a wedge at the other end.
float HammerHead(vec3 p)
{
    float neck = ss(0.24, 0.36, p.y) * ss(0.52, 0.42, p.y);
    float wedge = max(p.y - 0.76, 0.0) / 0.36;
    vec2 size = vec2(mix(0.29, 0.255, ss(0.3, 0.45, p.y)) - 0.07 * neck - 0.19 * wedge, 0.285 - 0.075 * neck);
    vec2 q = abs(p.xz) - size;
    float cut = 0.1 * (1.0 - 0.75 * wedge);
    float side = max(Rounded(q, 0.02), (q.x + q.y + cut) * 0.7071);
    // The face is slightly round.
    float dome = 0.3125 * dot(p.xz, p.xz);
    return Rounded(vec2(side, max(dome - p.y, p.y - 1.12)), 0.035);
}

float HammerHandle(vec3 p)
{
    float along = clamp(p.x / Grip.x, -0.13, 1.0);
    float thick = 0.082 + 0.03 * ss(0.35, 0.8, along) - 0.022 * ss(0.8, 0.93, along) + 0.03 * ss(0.92, 1.0, along);
    vec2 q = vec2(p.y - Grip.y + 0.05 * sin(along * 3.1), p.z * 1.3);
    return Rounded(vec2(length(q) - thick, abs(p.x - 0.5 * Grip.x + 0.16) - 0.5 * Grip.x - 0.16), 0.05);
}

float HammerShape(vec3 p) { return min(HammerHead(p), HammerHandle(p)); }

vec3 HammerNormal(vec3 p)
{
    // The four corners of a tetrahedron.
    const vec2 e = vec2(0.004, -0.004);
    return normalize(e.xyy * HammerShape(p + e.xyy) + e.yyx * HammerShape(p + e.yyx) + e.yxy * HammerShape(p + e.yxy) + e.xxx * HammerShape(p + e.xxx));
}

float Random3(vec3 cell)
{
    cell = fract(cell * vec3(0.1031, 0.1030, 0.0973));
    cell += dot(cell, cell.yzx + 33.33);
    return fract((cell.x + cell.y) * cell.z);
}

float Noise3(vec3 p)
{
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    const vec2 o = vec2(0.0, 1.0);
    vec4 near = vec4(Random3(i), Random3(i + o.yxx), Random3(i + o.xyx), Random3(i + o.yyx));
    vec4 far = vec4(Random3(i + o.xxy), Random3(i + o.yxy), Random3(i + o.xyy), Random3(i + o.yyy));
    vec4 all = mix(near, far, f.z);
    return mix(mix(all.x, all.y, f.x), mix(all.z, all.w, f.x), f.y);
}

// A simpler version of the studio: a lamp above and a strip at each side.
vec3 HammerStudio(vec3 d, float rough)
{
    float s = mix(0.05, 0.6, rough);
    vec3 c = mix(vec3(0.05, 0.055, 0.07), vec3(0.42, 0.44, 0.5), ss(-0.6, 1.0, d.y * 0.7 + d.z * 0.5));
    vec3 lamps = vec3(3.2) * ss(0.86 - s, 0.88 + s * 0.3, dot(d, normalize(vec3(-0.25, 0.8, 0.55))));
    lamps += vec3(1.6, 1.75, 1.95) * ss(0.84 - s, 0.86 + s * 0.4, dot(d, normalize(vec3(0.95, 0.12, 0.25))));
    lamps += vec3(1.3, 1.35, 1.45) * ss(0.84 - s, 0.86 + s * 0.4, dot(d, normalize(vec3(-0.95, -0.1, 0.2))));
    return c + lamps / (1.0 + 2.0 * s);
}

// p: on the surface. way: of the ray, not rotated.
vec3 HammerColor(vec3 p, vec3 way, float heat)
{
    vec3 own = HammerNormal(p);
    // Darker where the handle enters the head.
    float open = sat(0.25 + 0.75 * HammerShape(p + own * 0.12) / 0.12);
    float fromBelow = exp(-max(p.y, 0.0) * 2.4) * heat;
    vec3 color;

    if (HammerHandle(p) < HammerHead(p))
    {
        float rings = Noise3(vec3(p.x * 1.6, p.y * 26.0, p.z * 26.0)) * 0.6 + Noise3(vec3(p.x * 5.0, p.yz * 70.0)) * 0.4;
        vec3 n = FromHammer(own), wood = mix(vec3(0.030, 0.026, 0.025), vec3(0.115, 0.092, 0.080), rings);
        float lit = 0.35 + 1.5 * pow(sat(dot(n, normalize(vec3(-0.3, 0.8, 0.6)))), 1.3);
        color = wood * lit + HammerStudio(reflect(way, n), 0.55) * (0.025 + 0.2 * pow(sat(1.0 + dot(n, way)), 5.0));
        color += wood * HotGlow * max(0.4 - n.y * 0.6, 0.0) * fromBelow;
    }
    else
    {
        // Dents, and fine lines on the face.
        vec3 dents = vec3(Noise3(p * 9.0), Noise3(p * 9.0 + 7.0), Noise3(p * 9.0 + 13.0)) - 0.5;
        float lines = Noise3(vec3(p.x * 12.0, p.y * 160.0, p.z * 12.0)) - 0.5;
        float bright = ss(0.3, 0.2, p.y);
        // Edges, where the other side is near.
        float worn = ss(0.012, 0.05, 0.06 + HammerHead(p - own * 0.06));
        vec3 n = FromHammer(normalize(own + dents * mix(0.16, 0.04, bright) + vec3(0.0, lines * 0.05, 0.0)));
        float rough = mix(0.5, 0.26, bright) + 0.2 * (Noise3(p * 22.0) - 0.5);
        vec3 metal = mix(vec3(0.20, 0.215, 0.25), vec3(0.62, 0.65, 0.70), max(bright, worn * 0.8));
        color = mix(metal, vec3(0.9), 0.6 * pow(sat(1.0 + dot(n, way)), 5.0)) * HammerStudio(reflect(way, n), sat(rough));
        color += metal * HotGlow * (max(-n.y, 0.0) * 1.6 + 0.35) * fromBelow;
        // The face itself gets hot.
        color += HotGlow * exp(-max(p.y, 0.0) * 16.0) * heat * 0.6;
    }

    color *= open;
    return pow(sat(color * (1.0 + color * 0.12) / (1.0 + color * 0.30)), vec3(1.0 / 2.2));
}

// One exposure. at: from the hit, up is positive, relative to Place.z.
vec4 HammerSeen(vec2 at, float heat)
{
    vec3 eye = ToHammer(vec3(0.0, 0.0, HammerEye) / Place.w, Grip);
    vec3 way = normalize(vec3(at, -HammerEye)), inside = ToHammer(way, vec2(0.0));

    // Skip rays that miss a sphere around the hammer.
    vec3 middle = eye - vec3(1.0, 0.58, 0.0);
    float b = dot(middle, inside), d = b * b - dot(middle, middle) + 1.75 * 1.75;
    if (d < 0.0) return vec4(0.0);

    float t = -b - sqrt(d), end = -b + sqrt(d);
    // Width at a distance of 1.
    float pixel = 1.0 / (Place.z * HammerEye);
    // In pixels, for soft edges.
    float nearest = 1000.0, best = t;
    for (int i = 0; i < 90 && t < end; i++)
    {
        float away = HammerShape(eye + inside * t), pixels = away / (pixel * t);
        if (pixels < nearest)
        {
            nearest = pixels;
            best = t;
        }
        if (pixels < 0.1) break;
        t += away * 0.75;
    }

    float alpha = sat(1.0 - nearest);
    if (alpha <= 0.0) return vec4(0.0);
    return vec4(HammerColor(eye + inside * best, way, heat) * alpha, alpha);
}

void main()
{
    vec4 sum = vec4(0.0);
    int count = int(Swing.w);
    for (int n = 0; n < count; n++)
    {
        float part = float(n) / float(count);
        Swung = mix(Swing.x, Before.z, part);
        vec2 at = (vAt - mix(Place.xy, Before.xy, part)) / Place.z;
        sum += HammerSeen(vec2(at.x, -at.y), Swing.y);
    }
    // Fades out like the sparks.
    vec2 middle = vAt / Size.xy, at = min(middle, 1.0 - middle);
    result = sum / float(count) * Swing.z * ss(0.0, 0.08, at.x) * ss(0.0, 0.08, at.y);
}

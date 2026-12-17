#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// The sparks of one blow, SparksVS in Pad.hlsl. The constants are documented in Sparks.cs. Positions are relative to
// About.w, from the top left corner.
precision highp float;

uniform vec4 About, Hit;
out vec2 vAt, vMiddle; // offset from the centre of the line in points; position in the picture, 0..1
flat out vec4 vLook;   // half of the length and width, strength, flash

float random(float number, float what) { return fract(sin(number * 12.9898 + what * 78.233) * 43758.547); }

void main()
{
    int one = gl_VertexID / 6, corner = gl_VertexID % 6;
    vec2 q = vec2(corner == 1 || corner == 2 || corner == 4 ? 1.0 : -1.0, corner >= 2 && corner != 3 ? 1.0 : -1.0);
    float n = float(one) + Hit.z, t = About.x;
    vec2 hit = Hit.xy / About.w, middle = hit, along = vec2(1.0, 0.0);
    vec4 look = vec4(0.0, 0.32 * About.w, exp(-t * 11.0), 1.0);

    if (one > 0)
    {
        float angle = -3.14159 * (0.02 + (Hit.w > 0.0 ? 2.0 : 0.96) * random(n, 1.0)), speed = 0.3 + 1.3 * pow(random(n, 2.0), 1.5);
        float life = 0.45 + 0.85 * random(n, 3.0), before = max(0.0, t - 0.05);
        vec2 way = speed * vec2(cos(angle), sin(angle));
        vec2 from = hit + way * before + vec2(0.0, 0.75 * before * before), to = hit + way * t + vec2(0.0, 0.75 * t * t);
        middle = (from + to) / 2.0;
        along = normalize(to - from + vec2(1e-5, 0.0));
        look = vec4(distance(from, to) / 2.0 * About.w, 0.6 + 0.9 * random(n, 4.0), t < life ? 1.0 - t * t / (life * life) : 0.0, 0.0);
    }

    // Margin for the glow around a spark.
    float room = look.w > 0.0 ? look.y : 9.0;
    vec2 at = q * (vec2(look.x, 0.0) + room) * step(0.001, look.z);
    vec2 p = middle * About.w + along * at.x + vec2(-along.y, along.x) * at.y;
    vAt = at;
    vMiddle = p / About.yz;
    vLook = look;
    gl_Position = vec4(vMiddle.x * 2.0 - 1.0, 1.0 - vMiddle.y * 2.0, 0.0, 1.0);
}

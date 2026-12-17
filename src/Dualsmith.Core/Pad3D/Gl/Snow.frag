#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// Same as SnowPS in Pad.hlsl.
precision highp float;

uniform vec4 Color; // sRGB
in vec2 vP, vAt;
flat in vec3 vAbout;
out vec4 result;

float branch(vec2 p, float from, float size)
{
    vec2 way = vec2(0.5, 0.866), q = p - vec2(from, 0.0);
    return distance(q, way * clamp(dot(q, way), 0.0, size));
}

float shape()
{
    float r = length(vP);
    if (vAbout.z == 0.0) return 1.0 - smoothstep(0.35, 1.0, r);

    // All six arms are identical and symmetrical.
    const float sixth = 1.0472;
    float a = atan(vP.y, vP.x) + sixth * 6.5;
    a = abs(a - floor(a / sixth) * sixth - sixth / 2.0);
    vec2 p = r * vec2(cos(a), sin(a));
    float d = min(distance(p, vec2(min(p.x, 1.0), 0.0)), min(branch(p, 0.42, 0.3), branch(p, 0.7, 0.2)));
    return clamp((0.055 - d) * vAbout.x + 0.5, 0.0, 1.0);
}

void main()
{
    // Fades the flakes in and out.
    float edge = smoothstep(0.0, 0.18, min(vAt.y, 1.0 - vAt.y));
    float a = shape() * vAbout.y * edge;
    result = vec4(Color.rgb * a, a);
}

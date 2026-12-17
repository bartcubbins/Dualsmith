#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// Same as SparksPS in Pad.hlsl.
precision highp float;

uniform vec4 Color; // sRGB
in vec2 vAt, vMiddle;
flat in vec4 vLook;
out vec4 result;

void main()
{
    // Fades out towards the edge of the picture.
    vec2 edge = smoothstep(vec2(0.0), vec2(0.08), min(vMiddle, 1.0 - vMiddle));
    float strength = vLook.z * edge.x * edge.y;

    if (vLook.w > 0.0)
    {
        float r = length(vAt) / vLook.y;
        vec3 light = mix(vec3(0.96, 0.98, 1.0), vec3(0.5, 0.72, 1.0), smoothstep(0.0, 0.25, r));
        float a = strength * mix(0.67 * (1.0 - smoothstep(0.18, 1.0, r)), 1.0, 1.0 - smoothstep(0.0, 0.18, r));
        result = vec4(light * a, a);
        return;
    }

    float d = length(vec2(max(abs(vAt.x) - vLook.x, 0.0), vAt.y));
    float core = clamp(vLook.y + 0.5 - d, 0.0, 1.0), glow = 0.4 * exp(-d * d / 9.0) * (1.0 - smoothstep(6.0, 9.0, d));
    float a = strength * max(core, glow);
    result = vec4(mix(vec3(0.35, 0.64, 1.0), Color.rgb, core) * a, a);
}

#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// Same as WavesPS in Pad.hlsl.
precision highp float;

uniform vec4 Page;  // see Waves.vert
uniform vec4 Color; // sRGB, a: overall strength
in vec2 vFar, vAt;
out vec4 result;

void main()
{
    // The picture only covers a part of the page, so fade out towards its edge.
    float edge = smoothstep(0.0, 0.18, min(vAt.y, 1.0 - vAt.y));
    float a = clamp(0.55 * Page.w + 0.5 - abs(vFar.x), 0.0, 1.0) * vFar.y * edge * Color.a;
    result = vec4(Color.rgb * a, a);
}

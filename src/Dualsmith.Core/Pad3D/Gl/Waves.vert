#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// The waves on the first page of the phone, WavesVS in Pad.hlsl. The constants are documented in Waves.cs.
precision highp float;

uniform vec4 Page;  // width and height in pixels, time, pixels per point
out vec2 vFar, vAt; // offset from the centre of the line in pixels and its strength; position in the picture, 0..1

// Segments per line, also defined in PadView.
const float steps = 120.0;

float waveAt(float x, float place)
{
    float u = x / max(Page.x, 900.0 * Page.w), time = Page.z;
    float slope = 0.15 * sin(u * 4.1 - time * 0.17), ripple = 0.04 * sin(u * 8.7 + time * 0.21);
    float turn = sin(u * 3.4 + time * 0.13), own = 0.035 * sin(u * 6.0 + place * 6.0 + time * 0.19);
    return (0.52 + slope + ripple + place * 0.46 * turn + own) * Page.y;
}

// A triangle strip along each line, one pixel wider on both sides for the antialiased edges.
void main()
{
    float place = float(gl_InstanceID) / 19.0 - 0.5, side = float(gl_VertexID & 1) * 2.0 - 1.0;
    float x = float(gl_VertexID >> 1) / steps * Page.x;
    vec2 across = normalize(vec2((waveAt(x - 4.0, place) - waveAt(x + 4.0, place)) / 8.0, 1.0));
    float wide = 0.55 * Page.w + 1.0;
    vec2 p = vec2(x, waveAt(x, place)) + across * side * wide;

    vFar = vec2(side * wide, 0.3 - 0.42 * abs(place));
    vAt = p / Page.xy;
    gl_Position = vec4(vAt.x * 2.0 - 1.0, 1.0 - vAt.y * 2.0, 0.0, 1.0);
}

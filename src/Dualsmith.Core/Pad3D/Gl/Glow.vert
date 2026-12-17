#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// The glow on the wall behind the controller, GlowVS in Pad.hlsl.
precision highp float;

uniform vec4 Wall;  // half of the visible width and height
uniform vec4 Shift; // offset of the picture centre from the controller, only used by the Android app
out vec2 vP, vQ;

void main()
{
    vec2 q = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0;
    vP = q * Wall.xy + Shift.xy - vec2(0.0, 0.4);
    vQ = q;
    gl_Position = vec4(q, 0.0, 1.0);
}

#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// A rectangle that covers the whole picture.
precision highp float;

uniform vec4 Size; // of the picture in pixels
out vec2 vAt;

void main()
{
    vec2 at = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vAt = at * Size.xy;
    gl_Position = vec4(at.x * 2.0 - 1.0, 1.0 - at.y * 2.0, 0.0, 1.0);
}

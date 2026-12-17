#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// The snow on the first page of the phone, SnowVS in Pad.hlsl. The constants are documented in Snow.cs.
precision highp float;

uniform vec4 Page;    // width and height in pixels, time, pixels per point
out vec2 vP, vAt;     // offset from the centre of the flake, 1 at its edge; position in the picture, 0..1
flat out vec3 vAbout; // radius in pixels, strength, star

float random(float number, float what) { return fract(sin(number * 12.9898 + what * 78.233) * 43758.547); }

void main()
{
    float n = float(gl_InstanceID), scale = Page.w, time = Page.z;
    bool star = gl_InstanceID % 8 == 0;
    vec2 page = Page.xy / scale + 28.0;
    float near = star ? 0.6 + 0.4 * random(n, 1.0) : pow(random(n, 1.0), 1.6);
    float fall = random(n, 2.0) + time * (13.0 + 25.0 * near) / page.y;
    float sway = (6.0 + 12.0 * near) * sin(time * (0.25 + 0.35 * random(n, 3.0)) + 6.28 * random(n, 4.0));
    float side = random(n, 5.0) + (sway + time * 5.0 * near) / page.x;
    vec2 at = fract(vec2(side, fall)) * page - 14.0;
    float radius = (star ? 5.0 + 5.0 * random(n, 6.0) : 1.1 + 1.9 * near) * scale;
    float turn = 6.28 * random(n, 7.0) + time * (random(n, 8.0) - 0.5) * 0.7;

    // One pixel wider for the antialiased edge.
    vec2 q = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0;
    vec2 corner = q * (1.0 + 1.0 / radius), p = at * scale + corner * radius;
    vP = vec2(corner.x * cos(turn) - corner.y * sin(turn), corner.x * sin(turn) + corner.y * cos(turn));
    vAt = p / Page.xy;
    vAbout = vec3(radius, 0.22 + 0.5 * near, star ? 1.0 : 0.0);
    gl_Position = vec4(vAt.x * 2.0 - 1.0, 1.0 - vAt.y * 2.0, 0.0, 1.0);
}

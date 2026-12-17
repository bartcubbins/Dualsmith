#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// GLSL version of VS in Pad.hlsl for the Android app and the overlay. Keep both in sync.
precision highp float;

uniform mat4 World, ViewProj;
uniform vec4 Sway; // displacement of the tip of the hat, 0 for every other part

layout(location = 0) in vec3 aPos;
layout(location = 1) in vec4 aNormal;
layout(location = 2) in vec4 aTangent;
layout(location = 3) in vec2 aUv;

centroid out vec3 vWorld, vNormal, vLocal;
centroid out vec4 vTangent;
centroid out vec2 vUv;
centroid out float vAo;

void main()
{
    vec4 w = World * vec4(aPos + Sway.xyz * aUv.y, 1.0);
    gl_Position = ViewProj * w;
    vWorld = w.xyz;
    vNormal = mat3(World) * aNormal.xyz;
    vTangent = vec4(mat3(World) * aTangent.xyz, aTangent.w);
    vUv = aUv;
    vLocal = aPos;
    vAo = aNormal.w;
}

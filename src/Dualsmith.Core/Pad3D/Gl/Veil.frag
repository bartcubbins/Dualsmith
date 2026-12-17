#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
precision mediump float;

uniform vec4 Color; // premultiplied alpha
out vec4 result;

void main() { result = Color; }

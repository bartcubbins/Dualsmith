#version 300 es
// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only
// Same as GlowPS in Pad.hlsl.
precision highp float;

uniform vec4 Lightbar;                // a: overall intensity, 1 for a controller in front
uniform vec4 ShadowAt, Shadow, Slots; // see PadPose.Wall
in vec2 vP, vQ;
out vec4 result;

// Dithering by half a colour step prevents banding in slow gradients.
float grain(vec2 pixel) { return (fract(52.9829189 * fract(dot(floor(pixel), vec2(0.06711056, 0.00583715)))) - 0.5) / 255.0; }

// Squared distance from the centre of an ellipse, 1 on its edge.
float ellipse(vec2 p, vec4 shape) { return shape.x * p.x * p.x + 2.0 * shape.y * p.x * p.y + shape.z * p.y * p.y; }

float soft(vec2 p, vec2 size) { p /= size; return exp(-dot(p, p)); }

// The glow of the light bar behind the controller: a soft beam from each slot beside the touchpad, long upwards and
// short downwards.
float beam(vec2 d)
{
    return 0.20 * soft(d, vec2(3.2)) + 0.13 * soft(d, vec2(6.3)) + 0.05 * soft(d, vec2(12.5, d.y > 0.0 ? 12.5 : 5.8));
}

void main()
{
    // The aspect ratio varies, for example on phones. The glow must fade out before the edge of the picture, otherwise
    // the edge is visible.
    float edge = 1.0 - smoothstep(0.55, 1.0, max(abs(vP.x) / 15.0, abs(vP.y) / 15.0));
    edge *= 1.0 - smoothstep(0.6, 1.0, max(abs(vQ.x), abs(vQ.y)));
    float light = beam(vP - Slots.xy) + beam(vP - Slots.zw);
    float shadow = exp(-pow(ellipse(vP - ShadowAt.xy, Shadow), 1.5)) * 0.2;
    vec3 c = pow(clamp(Lightbar.rgb, 0.0, 1.0), vec3(1.0 / 2.2)) * light * edge;
    float a = clamp(max(shadow * edge, max(c.r, max(c.g, c.b))), 0.0, 1.0);
    result = clamp(vec4(min(c, vec3(a)) + grain(gl_FragCoord.xy), a + grain(gl_FragCoord.xy + 37.0)), 0.0, 1.0) * Lightbar.a;
}

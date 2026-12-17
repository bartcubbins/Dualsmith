// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

// The controller: textured PBR, lit by a procedural studio instead of an environment map.

cbuffer Piece : register(b0)
{
    row_major float4x4 World;
    row_major float4x4 ViewProj;
    float4 Eye;
    float4 Lightbar;              // linear rgb
    float4 Accent;                // linear rgb, a = how far this part is pressed
    float4 Touch0, Touch1;        // x, y, active
    float4 Misc;                  // part (see PadPart), touchpad pressed, mute LED, opacity
    float4 PlayerLeds;            // 1..4, brightness 0..1
    float4 PlayerLed5;            // x = 5th
    float4 Button;                // centre and radius of the part
    float4 Shell, Center;         // skin colours, linear rgb
    float4 Keys, Ink;             // skin: buttons and their symbols
    float4 Second;                // skin: second colour of the shell, a = finish (see PadFinish)
    float4 Sticks;                // skin: a = 0 keeps the black of the texture
    float4 LampFrom;              // scene (see PadScene): position of the lamp, a = brightness of the room
    float4 LampColor;
    float4 RightColor, LeftColor; // the light strips at the sides, a = share of the diffuse light
    float4 Sway;                  // displacement of the tip of the hat, 0 for every other part
};

Texture2D ColorMap : register(t0);
Texture2D NormalMap : register(t1);
Texture2D RoughMap : register(t2);
Texture2D LabelMap : register(t3);
SamplerState Smooth : register(s0);

struct VIn { float3 Pos : POSITION; float4 Normal : NORMAL; float4 Tangent : TANGENT; float2 Uv : TEXCOORD; };
// Centroid interpolation: at thin edges the pixel centre may be outside of the triangle, which would give wrong
// lighting.
struct VOut { float4 Pos : SV_Position; centroid float3 World : W; centroid float3 Normal : N; centroid float4 Tangent : T; centroid float2 Uv : U; centroid float3 Local : L; centroid float Ao : A; };

VOut VS(VIn i)
{
    VOut o;
    float4 w = mul(float4(i.Pos + Sway.xyz * i.Uv.y, 1), World);
    o.Pos = mul(w, ViewProj);
    o.World = w.xyz;
    o.Normal = mul(i.Normal.xyz, (float3x3)World);
    o.Tangent = float4(mul(i.Tangent.xyz, (float3x3)World), i.Tangent.w);
    o.Uv = i.Uv;
    o.Local = i.Pos;
    o.Ao = i.Normal.w;
    return o;
}

float Cover(float d) { return saturate(0.5 - d / max(fwidth(d), 1e-5)); }

float Segment(float2 p, float2 a, float2 b)
{
    float2 d = b - a;
    return length(p - a - d * saturate(dot(p - a, d) / dot(d, d)));
}

// Distance to the lines of a symbol, 1 = radius of a face button.
float Symbol(int part, float2 p)
{
    if (part == 3) return abs(length(p) - 0.57);
    p.x = abs(p.x);
    if (part == 2) return Segment(float2(p.x, abs(p.y)), 0, 0.42);
    if (part == 4) return abs(max(p.x, abs(p.y)) - 0.48);
    // The arrow of the D-pad, filled.
    if (part == 6)
    {
        bool isInside = p.y > 0.515 && dot(p, float2(0.749, 0.662)) < 0.438;
        return isInside ? 0 : min(Segment(p, float2(0, 0.662), float2(0.13, 0.515)), Segment(p, float2(0, 0.515), float2(0.13, 0.515)));
    }

    return min(Segment(p, float2(0, 0.60), float2(0.56, -0.36)), Segment(p, float2(0, -0.36), float2(0.56, -0.36)));
}

// LEDs 1, 2, 4 and 5 are evenly spaced, the 3rd is halfway between 2 and 4.
static const float LampX[5] = { -1.12, -0.373, 0, 0.373, 1.12 };

// The five player LEDs behind the frosted strip: white in the middle, violet around it.
float3 PlayerGlow(float x)
{
    float3 c = 0;
    [unroll] for (int k = 0; k < 5; k++)
    {
        float d = x - LampX[k];
        c += (k < 4 ? PlayerLeds[min(k, 3)] : PlayerLed5.x) * (float3(1.0, 0.97, 1.0) * 1.9 * exp(-d * d * 45) + float3(0.36, 0.32, 1.0) * 0.7 * exp(-d * d * 1.3));
    }

    return c;
}

// The label on the back. p: seen from behind, in centimetres, x to the right.
static const float2 LabelSize = float2(5.0, 1.953);
static const float LabelTop = 1.86;

float Label(float2 p)
{
    float2 uv = float2(p.x / LabelSize.x + 0.5, (LabelTop - p.y) / LabelSize.y);
    return LabelMap.Sample(Smooth, uv).r * (all(uv > 0 && uv < 1) ? 1 : 0);
}

// Same values as in PadFinish, 0 is plain plastic.
static const int Gloss = 1, Metallic = 2, Chameleon = 3, Chrome = 4, Fade = 5;

int Finish() { return (int)(Second.a + 0.5); }

// A grey that contrasts with every shell: darker on light ones, lighter on dark ones and on saturated metal.
float3 Print(float3 shell)
{
    bool isMetal = Finish() >= Metallic && Finish() <= Chrome;
    float light = dot(Shell.rgb, float3(0.3, 0.6, 0.1));
    if (isMetal) return min(Shell.r, min(Shell.g, Shell.b)) < 0.3 && light < 0.35 ? float3(0.6, 0.68, 0.7) : shell * 0.3;
    return light > 0.1 ? shell * lerp(0.36, 0.58, smoothstep(0.1, 0.4, light)) : 0.13;
}

// Skin colours instead of the white and black of the texture.
float3 Paint(float3 picture, float3 shell)
{
    float l = dot(picture, float3(0.3, 0.6, 0.1));
    return lerp(Center.rgb * min(l / 0.022, 2), shell * (l / 0.75), smoothstep(0.08, 0.35, l));
}

// Original PlayStation colours

bool IsRetro() { return Ink.a < 0.5; }

// The colours of the face button symbols.
float3 SymbolInk(int part)
{
    if (!IsRetro()) return Ink.rgb;
    if (part == 2) return float3(0.12, 0.50, 1.45);
    if (part == 3) return float3(1.50, 0.12, 0.25);
    return part == 4 ? float3(1.35, 0.52, 1.15) : float3(0.02, 0.95, 0.65);
}

// The PS button: raised letters on a tilted black plate. The P is red. The S goes from blue at the top through teal to
// yellow at the bottom, without blue in its left part.
float3 Sign(float3 p)
{
    float raised = smoothstep(0.045, 0.075, p.z - (2.044 + 0.258 * p.y));
    bool isP = p.y > 0.066 && p.x > -0.14 || p.x > -0.14 && p.x < 0.045;
    float3 teal = float3(0.005, 0.45, 0.34), yellow = float3(1.05, 0.47, 0.01);
    float3 left = lerp(yellow, teal, Cover(-p.y));
    float3 right = lerp(float3(0.009, 0.15, 0.62), teal, Cover(p.y - max(0.12 - p.x, -0.045)));
    right = lerp(right, yellow, Cover(p.y + 0.2));
    return lerp(0.004, isP ? float3(1.05, 0.005, 0.012) : p.x < 0 ? left : right, raised);
}

// Lighting

float3 KeyLight() { return normalize(LampFrom.xyz); }

// The colour of the lamp in reflections: white in the studio, slightly warmer on plastic.
float3 Mirrored() { return LampColor.rgb / float3(1, 0.985, 0.96); }

// A dark room with a large panel above and a light strip on each side.
float3 Studio(float3 d, float rough)
{
    float s = lerp(0.03, 0.55, rough);
    float3 c = lerp(float3(0.07, 0.072, 0.08), float3(0.34, 0.34, 0.375), smoothstep(-1, 1, d.y * 0.7 + d.z * 0.5)) * LampFrom.a;
    float3 top = normalize(LampFrom.xyz + float3(0.13, 0.18, -0.17));
    c += 2.5 * Mirrored() * smoothstep(0.88 - s, 0.88 + s * 0.35, dot(d, top)) / (1 + 2 * s);
    c += RightColor.rgb * smoothstep(0.86 - s, 0.86 + s * 0.4, dot(d, normalize(float3(0.95, 0.12, 0.25)))) / (1 + 2 * s);
    c += LeftColor.rgb * smoothstep(0.86 - s, 0.86 + s * 0.4, dot(d, normalize(float3(-0.95, -0.1, 0.2)))) / (1 + 2 * s);
    return c;
}

float3 Diffuse(float3 n)
{
    float3 c = lerp(float3(0.10, 0.10, 0.112), float3(0.31, 0.317, 0.335), saturate(n.y * 0.35 + n.z * 0.4 + 0.3)) * LampFrom.a;
    c += LampColor.rgb * pow(saturate(dot(n, KeyLight()) * 0.9 + 0.1), 1.5);
    c += LeftColor.rgb * LeftColor.a * saturate(dot(n, normalize(float3(-0.8, 0.05, 0.55))));
    return c + RightColor.rgb * RightColor.a * saturate(dot(n, normalize(float3(0.8, 0.05, 0.55))));
}

// Specular highlight of the lamp, GGX.
float3 Lamp(float rough, float3 n, float3 v)
{
    float a = max(rough * rough, 0.05), nh = saturate(dot(n, normalize(KeyLight() + v))), nl = saturate(dot(n, KeyLight()));
    float q = nh * nh * (a * a - 1) + 1;
    return Mirrored() * a * a / (3.14159 * q * q) * 0.25 / max(lerp(nl * saturate(dot(n, v)), 1, a * 0.5), 0.05) * nl;
}

// Fresnel reflectance. Zero for surfaces facing away, otherwise the edges of the seams would sparkle.
float Fresnel(float rough, float3 n, float3 v)
{
    float f0 = 0.04;
    return (f0 + (max(1 - rough, f0) - f0) * pow(1 - saturate(dot(n, v)), 5)) * smoothstep(-0.25, 0.05, dot(n, v));
}

float3 Shade(float3 albedo, float rough, float3 n, float3 v, float ao)
{
    float open = lerp(ao * ao, ao, 0.35);
    return albedo * Diffuse(n) * open + (Studio(reflect(-v, n), rough) * Fresnel(rough, n, v) * lerp(1, 0.75, rough) + Lamp(rough, n, v) * 0.044) * lerp(open * open, 1, 0.08);
}

// Shell finishes

// The shell colour at a point. p: in model space.
float3 ShellHere(float3 n, float3 v, float3 p)
{
    if (Finish() == Fade) return lerp(Second.rgb, Shell.rgb, smoothstep(-3.4, 3.4, p.y));
    // The first colour where the surface faces the viewer, the second one at grazing angles.
    if (Finish() == Chameleon)
    {
        // Mixed in a perceptual space to keep the intermediate colours bright. The gradient continues slightly past the
        // edge.
        float turned = 1 - smoothstep(0.5, 0.95, dot(n, v)) + 0.3 * smoothstep(0.45, 0.1, dot(n, v));
        float3 mixed = max(lerp(sqrt(Shell.rgb), sqrt(Second.rgb), turned), 0);
        return mixed * mixed;
    }

    return Shell.rgb;
}

// The room reflected in a clear coat: the panel above looks like a window with straight edges, slightly brighter on one
// side. blur: 0 to 1. Reflections on the coarse grain of the back have no sharp edges.
float3 Room(float3 d, float blur)
{
    float3 z = normalize(LampFrom.xyz + float3(0.13, 0.18, -0.17)), x = normalize(float3(z.z + 1e-3, 0, -z.x)), y = cross(z, x);
    float2 q = float2(dot(d, x), dot(d, y)) / max(dot(d, z), 0.05);
    float wide = 0.55 * blur;
    float2 edge = smoothstep(0.05 + wide, -0.03 - wide, abs(q) - float2(0.78, 0.36));
    float window = edge.x * edge.y * step(0.05, dot(d, z)) * (1 + 0.45 * q.x - 0.5 * q.y);
    return Studio(d, 0.35 + 0.2 * blur) * 0.55 + 3.4 * Mirrored() * window * lerp(1, 0.45, blur);
}

// Chrome reflections: dark ground, a bright line above the horizon, and the lamps.
float3 Mirror(float3 d, float blur)
{
    // The front is tilted, which shifts the horizon.
    float up = d.y + 0.42;
    float wide = lerp(0.05, 0.5, blur);
    float3 ground = lerp(float3(0.30, 0.29, 0.28), lerp(0.03, 0.12, blur), smoothstep(-0.75, 0, up));
    float3 sky = lerp(float3(1.25, 1.27, 1.3) * lerp(1, 0.7, blur), float3(0.22, 0.25, 0.32), smoothstep(0, 0.9, up));
    return lerp(ground, sky, smoothstep(-wide, wide, up)) * lerp(LampFrom.a, Mirrored(), 0.6) + Studio(d, lerp(0.06, 0.4, blur)) * 0.35 + Room(d, blur) * 0.3;
}

// The noise axes are rotated, otherwise flat surfaces would show rings.
float3 Sand(float3 p, float size) { return mul(float3x3(0.36, 0.48, -0.8, -0.8, 0.6, 0, 0.48, 0.64, 0.6), p) * size; }

// Fades grains that are smaller than a pixel to avoid flickering.
float SandFades(float3 q) { return saturate(1.6 - length(fwidth(q)) * 0.4); }

float3 Random(float3 cell)
{
    cell = frac(cell * float3(0.1031, 0.1030, 0.0973));
    cell += dot(cell, cell.yxz + 33.33);
    return frac((cell.xxy + cell.yxx) * cell.zyx);
}

// Fine grain in the paint: brightness variation around 0.
float Flakes(float3 p)
{
    float3 q = Sand(p, 55);
    return (Random(floor(q)).x - 0.5) * SandFades(q);
}

// Metal flakes with random orientations. A flake flashes when it reflects a lamp towards the viewer, so they sparkle
// while the controller moves.
float3 Glitter(float3 p, float3 n, float3 v, float size)
{
    float3 q = Sand(p, size), lean = Random(floor(q));
    float3 d = reflect(-v, normalize(n + mul(lean - 0.5, (float3x3)World) * 0.75));
    float3 lamps = 1.0 * Mirrored() * pow(saturate(dot(d, KeyLight())), 70);
    lamps += RightColor.rgb * pow(saturate(dot(d, normalize(float3(0.95, 0.12, 0.25)))), 40);
    lamps += LeftColor.rgb * pow(saturate(dot(d, normalize(float3(-0.95, -0.1, 0.2)))), 40);
    return lamps * smoothstep(0.62, 0.3, length(frac(q) - 0.5)) * SandFades(q);
}

// The back is coarse where it is held, the front is almost smooth. z: of the normal in model space.
float Behind(float z) { return smoothstep(0.15, -0.25, z); }

// Roughness of the clear coat. Most paints are satin, otherwise the plastic would look like glass.
float Blur() { return Finish() == Chrome ? 0.25 : Finish() == Gloss ? 0.3 : 1; }

// How much of the plastic grain is visible through the paint. x: across the controller.
float GrainOfPaint(float x, float z)
{
    // Covered by the clear coat.
    float hidden = Finish() == Chrome ? 0.22 : Finish() == Gloss ? 0.4 : 1;
    return lerp(0.7, lerp(0.9, 1.6, smoothstep(2.6, 3.8, abs(x))), Behind(z)) * hidden;
}

// Compresses highlights so that they keep their colour and shape.
float3 Calm(float3 c)
{
    const float from = 0.55, room = 0.6;
    float light = max(dot(c, float3(0.3, 0.6, 0.1)), 1e-4), over = max(light - from, 0);
    return c * (min(light, from) + room * (1 - exp(-over / room))) / light;
}

float3 Lacquer(float3 color, float3 n, float3 v, float ao, float3 p, float blur)
{
    int finish = Finish();
    float3 d = reflect(-v, n);
    float open = lerp(ao * ao, ao, 0.35), shine = lerp(open * open, 1, 0.08);
    float faces = saturate(dot(n, v));
    if (finish == Chrome) return Calm(lerp(color, 1, 0.5 * pow(1 - faces, 5)) * Mirror(d, blur) * lerp(shine, 1, 0.35));

    // The paint has tinted reflections, the clear coat above it white ones. At grazing angles the light travels further
    // through the paint, which makes it more saturated.
    float metal = finish == Metallic ? 0.72 : finish == Chameleon ? 0.62 : 0;
    color = pow(max(color, 1e-4), 1 + 0.15 * (1 - faces));
    float3 paint = color * Diffuse(n) * open * (1 - metal) + color * (Studio(d, 0.42) * 1.6 + 0.12 * LampFrom.a + Lamp(0.42, n, v) * 1.1) * metal * shine;
    if (metal > 0)
    {
        // Metal is brighter when facing the viewer and darker at grazing angles.
        paint *= lerp(0.88, 1.05, smoothstep(0.2, 0.95, faces));
    }

    // Chameleon is a pearl paint with grains too fine to see.
    if (finish == Metallic)
    {
        paint *= 1 + 0.35 * Flakes(p);
        paint += lerp(color, 1, 0.35) * (Glitter(p, n, v, 48) * 0.5 + Glitter(p + 7, n, v, 26) * 0.25) * metal * shine;
    }

    return Calm(paint + (Room(d, blur) * Fresnel(lerp(0.1, 0.45, blur), n, v) + Lamp(lerp(0.2, 0.4, blur), n, v) * 0.05) * shine);
}

float3 ToneMap(float3 c)
{
    c = c * (1 + c * 0.12) / (1 + c * 0.30);
    return pow(saturate(c), 1 / 2.2);
}

// The face buttons and the D-pad are solid clear plastic with a coloured plate at the bottom. The directions of the
// D-pad are turned so that they all point up.
float2 Outward(int part)
{
    float2 d = Button.xy - float2(-4.98, 2.21);
    if (part != 6) return float2(0, 1);
    return abs(d.x) > abs(d.y) ? float2(sign(d.x), 0) : float2(0, sign(d.y));
}

float2 Turn(float2 p, float2 up) { return float2(p.x * up.y - p.y * up.x, dot(p, up)); }

// The plate is not a part of the model: its slope in x and y and the height of its middle, in centimetres. It lies along
// the shell.
float3 Plate(int part, float2 outward)
{
    if (part == 6 && outward.x != 0) return outward.x > 0 ? float3(-0.029, 0.014, 2.41) : float3(0.027, -0.152, 2.335);
    if (part == 6) return outward.y > 0 ? float3(0.034, -0.054, 2.39) : float3(-0.039, -0.114, 2.34);
    if (part == 2) return float3(-0.042, 0.175, 2.314);
    if (part == 3) return float3(-0.272, 0, 2.286);
    return part == 4 ? float3(0, 0.024, 2.442) : float3(-0.042, -0.089, 2.394);
}

// p: from the middle of the button.
float OverPlate(float3 place, float3 p) { return p.z - place.z - dot(place.xy, p.xy); }

// The right half of the outline of a D-pad button: normals and distances of its edges.
static const float3 Edges[4] = { float3(1, 0, 0.45), float3(0, 1, 0.55), float3(0.8, 0.6, 0.6), float3(0.654, -0.757, 0.43) };

// How far a ray inside the plastic is from the wall. facing: the normal of the wall.
float ToWall(int part, float2 p, float2 way, out float2 facing)
{
    if (part != 6)
    {
        const float wall = 0.49;
        float a = max(dot(way, way), 1e-5), h = dot(p, way);
        float t = (sqrt(max(h * h - a * min(dot(p, p) - wall * wall, 0), 0)) - h) / a;
        facing = normalize(p + way * t);
        return t;
    }

    float nearest = 100;
    facing = float2(0, 1);
    [unroll] for (int i = 0; i < 8; i++)
    {
        float3 edge = Edges[i & 3] * float3(i < 4 ? 1 : -1, 1, 1);
        float toward = dot(way, edge.xy), t = max(edge.z - dot(p, edge.xy), 0) / max(toward, 1e-5);
        if (toward > 0 && t < nearest)
        {
            nearest = t;
            facing = edge.xy;
        }
    }

    return nearest;
}

// Follows a ray inside the plastic to the plate. The walls reflect it, so the background is never visible.
// Returns the position on the plate and the remaining light, 1 without a reflection.
float3 ThroughPlastic(int part, float3 place, float3 from, float3 way)
{
    const float thick = 0.18;
    float2 p = from.xy;
    float height = OverPlate(place, from), fall = dot(place.xy, way.xy) - way.z, light = 1;
    // Up to the surface and back.
    if (fall < 0) height = 2 * thick - height;
    float left = max(height, 0) / max(abs(fall), 0.12);
    [loop] for (int i = 0; i < 5; i++)
    {
        float2 facing;
        float t = ToWall(part, p, way.xy, facing);
        p += way.xy * min(t, left);
        left -= t;
        if (left <= 0) break;
        way.xy = reflect(way.xy, facing);
        light *= 0.9;
    }

    return float3(p, light);
}

float3 ClearButton(int part, float press, float3 local, float3 n, float3 v)
{
    float2 outward = Outward(part), back = float2(-outward.x, outward.y);
    float3 place = Plate(part, outward), m = mul((float3x3)World, n);
    // Real plastic has 1.5, but then the bevel shows the symbol twice.
    float3 way = refract(-mul((float3x3)World, v), m, 1 / 1.08);
    float3 from = float3(Turn(local.xy - Button.xy, outward), local.z);
    float3 seen = ThroughPlastic(part, place, from, float3(Turn(way.xy, outward), way.z));
    float2 e = seen.xy / (part == 6 ? 0.5 : Button.w);
    float edge = Symbol(part, e) - 0.045;
    // No symbol in the reflections. The limit hides the jumps between them.
    float ink = seen.z < 1 ? 0 : saturate(0.5 - edge / clamp(fwidth(edge), 1e-5, 0.06));
    float3 color = lerp(Keys.rgb * lerp(1, 0.72, smoothstep(0.55, 1.0, length(e - float2(-0.06, -0.12)))), part == 6 ? Ink.rgb : SymbolInk(part), ink);
    // The symbols of pressed buttons light up white.
    color = lerp(color, lerp(Accent.rgb, 1, ink), press);
    float3 up = normalize(float3(Turn(-place.xy, back), 1));
    float3 below = color * Diffuse(mul(up, (float3x3)World)) * seen.z + Accent.rgb * press * 0.3 * (1 - ink);
    below += Studio(reflect(-v, n), 0.15) * Fresnel(0.1, n, v);

    // The bevelled edge is dark towards the light and bright on the opposite side.
    const float2 lamp = normalize(float2(-0.35, 0.94));
    float2 d = (local.xy - Button.xy) / Button.w;
    float bevel, inner, rim, lit;
    if (part == 6)
    {
        // The model has this edge.
        float slope = length(m.xy);
        bevel = smoothstep(0.12, 0.5, slope);
        inner = smoothstep(0.08, 0.3, slope) * smoothstep(0.7, 0.4, slope);
        rim = smoothstep(1.0, 0.8, slope);
        lit = dot(m.xy / max(slope, 1e-4), lamp);
    }
    else
    {
        float r = length(d), w = fwidth(r);
        bevel = smoothstep(0.85 - w, 0.89 + w, r);
        inner = smoothstep(0.035 + w, 0, abs(r - 0.86));
        rim = smoothstep(1.02, 0.90, r);
        lit = dot(d / max(r, 1e-4), lamp);
    }

    float dark = bevel * (0.06 + 0.30 * smoothstep(-0.1, 0.9, lit)) + inner * 0.22 * smoothstep(0.3, -0.6, lit);
    float light = bevel * 0.55 * smoothstep(0.15, 0.95, -lit) * rim;
    light += inner * 0.30 * smoothstep(-0.2, 0.8, lit);
    if (part != 6)
    {
        // Highlights in the bevel.
        light += 0.75 * smoothstep(0.10, 0.02, length(d - float2(0.52, -0.74)));
        light += 0.60 * smoothstep(0.075, 0.015, length(d - float2(-0.60, 0.66)));
    }

    // Reflection of the window on the surface.
    float sheen = 0.07 * (1 - bevel) * smoothstep(-0.10, 0.12, d.y - d.x * 0.35 - 0.12 + reflect(-v, n).y * 0.4);
    light += sheen + 0.35 * pow(1 - saturate(dot(n, v)), 4) * (1 - bevel);
    light = min(light, 1);
    float3 clear = min(light + ToneMap(below) * (1 - max(saturate(dark), light * 0.8)), 1);

    // Coloured plastic below the plate.
    float3 foot = ToneMap(Shade(lerp(Keys.rgb, Accent.rgb, press), 0.35, n, v, 0.85));
    return lerp(clear, foot, smoothstep(0.004, -0.004, OverPlate(place, from)));
}

// The USB-C port. The material is stored in Uv.x, see Socket.cs in tools/PadModelBuilder.
float3 Socket(VOut i, float3 n, float3 v)
{
    if (i.Uv.x < 0.5) return Shade(ShellHere(n, v, i.Local), 0.5, n, v, i.Ao);
    if (i.Uv.x > 1.5 && i.Uv.x < 2.5) return Shade(0.012, 0.5, n, v, i.Ao);
    // Steel, and gold for the contacts.
    float3 metal = i.Uv.x < 1.5 ? float3(0.60, 0.61, 0.64) : float3(0.95, 0.62, 0.20);
    return metal * (Mirror(reflect(-v, n), 0.6) * 0.8 + 0.12 * LampFrom.a) * lerp(i.Ao, 1, 0.12);
}

// The Santa hat: white fur where Uv.x is 1, red felt elsewhere. Both are fully diffuse. Nap is low-frequency noise for
// the cloth, three values around 0.
float3 Nap(float3 p, float size)
{
    float3 q = Sand(p, size), cell = floor(q), way = q - cell;
    way = way * way * (3 - 2 * way);
    float3 sum = 0;
    for (int i = 0; i < 8; i++)
    {
        float3 corner = float3(i & 1, i >> 1 & 1, i >> 2), near = 1 - abs(corner - way);
        sum += near.x * near.y * near.z * Random(cell + corner);
    }

    return (sum - 0.5) * SandFades(q);
}

float3 Hat(VOut i, float3 n, float3 v)
{
    float edge = 1 - saturate(dot(n, v));
    if (i.Uv.x > 0.5) return (0.92 * Diffuse(n) + 0.16 * edge * edge * LampFrom.a) * i.Ao;

    // Random nap direction gives the cloth slight brightness variations and no specular.
    float3 nap = Nap(i.Local, 10) * 0.3 + Nap(i.Local, 24);
    n = normalize(n + mul(nap, (float3x3)World) * 0.55);
    float3 cloth = float3(0.40, 0.014, 0.022) * (1 + 0.3 * nap.x) * Diffuse(n);
    // Rim light from fine fibres at grazing angles.
    return (cloth + float3(0.34, 0.045, 0.05) * edge * edge * (1 + nap.y) * LampFrom.a) * i.Ao;
}

float4 PS(VOut i, bool front : SV_IsFrontFace) : SV_Target
{
    int part = (int)Misc.x;
    float press = Accent.a;
    float3 v = normalize(Eye.xyz - i.World);
    float3 n = normalize(i.Normal), even = n;
    if (part >= 2 && part <= 6) return float4(ClearButton(part, press, i.Local, n, v), 1);
    float3 t = normalize(i.Tangent.xyz - n * dot(n, i.Tangent.xyz));
    // 128 means flat, not 127.5
    float2 bump = NormalMap.Sample(Smooth, i.Uv).xy * 2 - 1 - 1.0 / 255;
    // Finer grain.
    if (part == 0 || part == 13) bump *= 0.6;
    float3 picture = ColorMap.Sample(Smooth, i.Uv).rgb;
    // The sticks keep the black of the texture. With the retro colours the bumpers and triggers do too.
    bool isPainted = part != 1 && !(IsRetro() && (part == 11 || part == 12));
    // The finish only applies to the coloured shell.
    bool isShell = isPainted && Finish() > 0 && (part == 0 || part >= 11 && part <= 13);
    float coat = isShell ? smoothstep(0.08, 0.35, dot(picture, float3(0.3, 0.6, 0.1))) : 0;
    float back = mul((float3x3)World, n).z, behind = Behind(back);
    bump *= lerp(1, GrainOfPaint(i.Local.x, back), coat);
    n = normalize(t * bump.x + cross(n, t) * i.Tangent.w * bump.y + n * sqrt(saturate(1 - dot(bump, bump))));

    // Create and Options are not painted with the shell and look like the other buttons.
    float3 shell = Finish() > 0 && (part == 7 || part == 8) ? Keys.rgb : ShellHere(even, v, i.Local);
    float3 albedo = isPainted ? Paint(picture, shell) : part == 1 ? picture * float3(0.66, 0.68, 0.8) : picture;
    if (part == 1 && Sticks.a > 0) albedo = Sticks.rgb * min(dot(picture, float3(0.3, 0.6, 0.1)) / 0.022, 2);
    float rough = clamp(RoughMap.Sample(Smooth, i.Uv).r, 0.08, 1);
    // Detail smaller than a pixel increases the roughness instead of sparkling.
    float3 change = fwidth(n);
    rough = sqrt(rough * rough + min(dot(change, change), 0.35));
    float3 glow = 0;
    float2 b = i.Local.xy;

    // The dark area under the sticks.
    if (part == 15) return float4(0.045, 0.045, 0.05, 1);
    if (part == 16) return float4(ToneMap(Socket(i, even, v)), 1);
    if (part == 17) return float4(ToneMap(Hat(i, even, v)), 1);

    if (part == 14)
    {
        // The frosted light guide around the touchpad: the lightbar colour at the sides, the player LEDs at the bottom.
        float low = smoothstep(2.0, 1.75, b.y);
        albedo = lerp(0.05, 0.13, low);
        rough = 0.35;
        // The light sources are at the sides, so the light fades towards the middle of the top edge.
        float top = exp(-max(2.95 - abs(b.x), 0) * 1.6);
        float side = lerp(smoothstep(2.3, 2.9, abs(b.x)), top, smoothstep(3.0, 4.2, b.y)) * smoothstep(1.5, 2.2, b.y);
        glow = Lightbar.rgb * (side * 1.6 + 0.004) + PlayerGlow(b.x) * low * lerp(0.55, 1, smoothstep(0.13, 0.02, abs(b.y - 1.55))) + Accent.rgb * press * 0.8;
    }
    else if (part == 13)
    {
        albedo = lerp(albedo, Accent.rgb, press * 0.75);
        [unroll] for (int f = 0; f < 2; f++)
        {
            float4 touch = f == 0 ? Touch0 : Touch1;
            if (touch.z < 0.5) continue;
            float r = length(b - touch.xy);
            albedo = lerp(albedo, Accent.rgb, Cover(r - 0.22));
            glow += Accent.rgb * (exp(-r * r * 6) * 0.45 + Cover(abs(r - 0.34) - 0.02) * 0.6);
        }
    }
    else if (part != 0)
    {
        if (part == 9 && IsRetro()) albedo = Sign(i.Local);
        albedo = lerp(albedo, Accent.rgb, press);
        glow = Accent.rgb * press * 0.3;
        if (part == 10) glow += float3(1.0, 0.36, 0.03) * Misc.z * 1.3;
    }
    else
    {
        // The charging contacts at the bottom: gold plates that fill their grooves.
        if (b.y < -1.4 && abs(b.x) < 0.85 && i.Local.z > 0.2 && i.Local.z < 0.82)
        {
            float2 pin = float2(abs(abs(b.x) - 0.533) - 0.124, i.Local.z - 0.478);
            float edge = length(float2(pin.x, max(abs(pin.y) - 0.07, 0))) - 0.08;
            float gold = Cover(edge);
            // Darker along the wall.
            albedo = lerp(albedo, float3(0.95, 0.62, 0.20) * lerp(1, 0.45, smoothstep(-0.03, 0, edge)), gold);
            rough = lerp(rough, 0.4, gold);
            // Metal is brighter than plastic of the same colour.
            glow = float3(0.16, 0.10, 0.03) * gold;
        }

        // Prints are on top of the clear coat.
        float label = i.Local.z < 0 && mul((float3x3)World, normalize(i.Normal)).z < -0.3 ? Label(float2(-b.x, b.y)) : 0;
        // "SONY" beside the port.
        if (abs(b.x) < 0.95 && b.y > 4.35 && i.Local.z > 0 && i.Local.z < 0.55) label = smoothstep(0.65, 0.4, dot(picture, float3(0.3, 0.6, 0.1)));
        albedo = lerp(albedo, Print(albedo), label);
        coat *= 1 - label;

        // The speaker below the Mute button.
        if (i.Local.z > 0) glow += Accent.rgb * press * 0.7 * smoothstep(0.3, 0, length(max(abs(b - float2(0, 1.08)) - float2(0.6, 0.12), 0)));

        // The player LEDs illuminate the plastic below them.
        if (i.Local.z > 0) glow += PlayerGlow(b.x) * 0.035 * exp(-max(1.46 - b.y, 0) * 9) * step(b.y, 1.6);

        // Soft shadow of the caps on the shell.
        float gap = min(min(length(b - float2(4.98, 3.385)), length(b - float2(3.81, 2.205))), min(length(b - float2(4.98, 1.03)), length(b - float2(6.155, 2.21))));
        float2 print = float2(abs(b.x) - 3.85, b.y - 4.6);
        float l = dot(picture, float3(0.3, 0.6, 0.1));
        // Icons of Create and Options.
        if (max(abs(print.x), abs(print.y)) < 0.45 && i.Local.z > 0) albedo = lerp(albedo, IsRetro() ? Shell.rgb * 0.12 : Ink.rgb, smoothstep(0.55, 0.25, l));
        // Microphone.
        if (abs(b.x) < 0.35 && b.y < -0.3 && b.y > -1.3 && i.Local.z > 0) albedo = lerp(albedo, 0.35, smoothstep(0.05, 0.35, l));
        if (i.Local.z > 0) albedo *= 1 - 0.38 * smoothstep(0.68, 0.48, gap);
    }

    // The winding order is reversed, so front faces are the inside. They are only visible through the seams and
    // rendered dark.
    if (front) return float4(ToneMap(albedo * 0.2), 1);
    // Darkens black parts and sticks that face away from the lamp to add depth.
    float black = part == 1 ? 1 : part == 0 && !IsRetro() ? smoothstep(0.35, 0.08, dot(picture, float3(0.3, 0.6, 0.1))) : 0;
    // Some of them are not black.
    black *= saturate(1.2 - 6 * dot(albedo, float3(0.3, 0.6, 0.1)));
    float3 lit = Shade(albedo, rough * lerp(1, 0.88, black), n, v, i.Ao) * lerp(1, lerp(0.3, 1.12, smoothstep(-0.6, 0.45, n.y)), black);
    if (coat > 0) lit = lerp(lit, Lacquer(albedo, n, v, i.Ao, i.Local, lerp(0.7, 1, behind) * Blur()), coat);
    return float4(ToneMap(lit + glow), 1);
}

// Shadow and glow behind the controller

struct GOut { float4 Pos : SV_Position; float2 P : P; float2 Uv : U; };

// Dithering by half a colour step prevents banding in slow gradients.
float Grain(float2 pixel)
{
    return (frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))) - 0.5) / 255;
}

GOut GlowVS(uint id : SV_VertexID)
{
    float2 q = float2(id & 1, id >> 1) * 2 - 1;
    GOut o;
    // A full-screen wall behind the controller.
    o.P = q * (Eye.z + 5.2) / float2(ViewProj._m00, ViewProj._m11) - float2(0, 0.4);
    o.Uv = float2(q.x + 1, 1 - q.y) / 2;
    o.Pos = float4(q, 0, 1);
    return o;
}

// Squared distance from the centre of an ellipse, 1 on its edge.
float Ellipse(float2 p, float3 shape) { return shape.x * p.x * p.x + 2 * shape.y * p.x * p.y + shape.z * p.y * p.y; }

float Soft(float2 p, float2 size) { p /= size; return exp(-dot(p, p)); }

// The glow of the light bar behind the controller: a soft beam from each slot beside the touchpad, long upwards and
// short downwards. d: offset from the upper end of the slot, in centimetres on the wall. The same constants are in
// Glow.frag and in LightShape on Linux.
float Beam(float2 d)
{
    return 0.20 * Soft(d, 3.2) + 0.13 * Soft(d, 6.3) + 0.05 * Soft(d, float2(12.5, d.y > 0 ? 12.5 : 5.8));
}

// The shadow. Accent: its centre. Button: its shape, see PadPose.Outline. The glow is part of the page and only drawn
// here for the overlay preview. Lightbar.a: 1 = with glow. Misc: the positions of the slots, see PadPose.Wall.
float4 GlowPS(GOut i) : SV_Target
{
    float2 p = i.P;
    // The aspect ratio varies. The shadow must fade out before the edge of the picture, otherwise the edge is visible.
    float2 q = abs(i.Uv * 2 - 1);
    float edge = smoothstep(1, 0.55, max(abs(p.x), abs(p.y)) / 15) * smoothstep(1, 0.6, max(q.x, q.y));
    float shadow = exp(-pow(Ellipse(p - Accent.xy, Button.xyz), 1.5)) * 0.2;
    float light = (Beam(p - Misc.xy) + Beam(p - Misc.zw)) * Lightbar.a;
    float3 c = pow(saturate(Lightbar.rgb), 1 / 2.2) * light * edge;
    float a = saturate(max(shadow * edge, max(c.r, max(c.g, c.b))));
    return saturate(float4(min(c, a) + Grain(i.Pos.xy), a + Grain(i.Pos.xy + 37)));
}

// Downscaling

Texture2D<float4> Big : register(t0);

struct FOut { float4 Pos : SV_Position; float2 Uv : U; };

FOut FullVS(uint id : SV_VertexID)
{
    FOut o;
    o.Uv = float2(id & 1, id >> 1) * 2;
    o.Pos = float4(o.Uv.x * 2 - 1, 1 - o.Uv.y * 2, 0, 1);
    return o;
}

// The intensity mask of one beam, coloured later. Accent: corner and size of the picture relative to the slot.
float4 LightPS(FOut i) : SV_Target
{
    float k = Beam(Accent.xy + i.Uv * Accent.zw);
    // Stronger dithering, because colours close to the page colour only use a part of the range and would show banding.
    return saturate(k + 4 * Grain(i.Pos.xy) * smoothstep(0, 4.0 / 255, k)).xxxx;
}

float4 NothingPS(FOut i) : SV_Target { return 0; }

// Waves behind the home page. The constants are documented in Waves.cs. Accent: page size in pixels, time, pixels per
// point. Misc.x: right edge of the navigation pane.

// Segments per line, also defined in PadRenderer.
static const int WaveSteps = 120;

// Offset from the centre of the line, strength.
struct WOut { float4 Pos : SV_Position; noperspective float2 Far : F; };

float WaveAt(float x, float place)
{
    float u = x / max(Accent.x, 900 * Accent.w), time = Accent.z;
    float slope = 0.15 * sin(u * 4.1 - time * 0.17), ripple = 0.04 * sin(u * 8.7 + time * 0.21);
    float turn = sin(u * 3.4 + time * 0.13), own = 0.035 * sin(u * 6 + place * 6 + time * 0.19);
    return (0.52 + slope + ripple + place * 0.46 * turn + own) * Accent.y;
}

// A triangle strip along each line, one pixel wider on both sides for the antialiased edges.
WOut WavesVS(uint id : SV_VertexID, uint number : SV_InstanceID)
{
    float place = number / 19.0 - 0.5, side = (id & 1) * 2.0 - 1;
    float x = (id >> 1) / (float)WaveSteps * Accent.x;
    float2 across = normalize(float2((WaveAt(x - 4, place) - WaveAt(x + 4, place)) / 8, 1));
    float wide = 0.55 * Accent.w + 1;
    float2 p = float2(x, WaveAt(x, place)) + across * side * wide;

    WOut o;
    o.Pos = float4(p.x / Accent.x * 2 - 1, 1 - p.y / Accent.y * 2, 0, 1);
    o.Far = float2(side * wide, (0.3 - 0.42 * abs(place)) * lerp(0.42, 1, smoothstep(-60, 60, (x - Misc.x) / Accent.w)));
    return o;
}

float4 WavesPS(WOut i) : SV_Target { return (saturate(0.55 * Accent.w + 0.5 - abs(i.Far.x)) * i.Far.y).xxxx; }

// Snow behind the home page. The constants are documented in Snow.cs. Accent and Misc.x are the same as for the waves.

// Radius in pixels, strength, star.
struct SOut { float4 Pos : SV_Position; noperspective float2 P : P; nointerpolation float3 About : A; };

float Random(uint number, float what) { return frac(sin(number * 12.9898 + what * 78.233) * 43758.547); }

SOut SnowVS(uint id : SV_VertexID, uint number : SV_InstanceID)
{
    float scale = Accent.w, time = Accent.z, star = number % 8 == 0;
    float2 page = Accent.xy / scale + 28;
    float near = star ? 0.6 + 0.4 * Random(number, 1) : pow(Random(number, 1), 1.6);
    float fall = Random(number, 2) + time * (13 + 25 * near) / page.y;
    float sway = (6 + 12 * near) * sin(time * (0.25 + 0.35 * Random(number, 3)) + 6.28 * Random(number, 4));
    float side = Random(number, 5) + (sway + time * 5 * near) / page.x;
    float2 at = frac(float2(side, fall)) * page - 14;
    float radius = (star ? 5 + 5 * Random(number, 6) : 1.1 + 1.9 * near) * scale;
    float turn = 6.28 * Random(number, 7) + time * (Random(number, 8) - 0.5) * 0.7;

    // One pixel wider for the antialiased edge.
    float2 corner = (float2(id & 1, id >> 1) * 2 - 1) * (1 + 1 / radius), p = at * scale + corner * radius;
    SOut o;
    o.Pos = float4(p.x / Accent.x * 2 - 1, 1 - p.y / Accent.y * 2, 0, 1);
    o.P = float2(corner.x * cos(turn) - corner.y * sin(turn), corner.x * sin(turn) + corner.y * cos(turn));
    o.About = float3(radius, (0.22 + 0.5 * near) * lerp(0.42, 1, smoothstep(-60, 60, (p.x - Misc.x) / scale)), star);
    return o;
}

float Branch(float2 p, float from, float length)
{
    float2 way = float2(0.5, 0.866), q = p - float2(from, 0);
    return distance(q, way * clamp(dot(q, way), 0, length));
}

float4 SnowPS(SOut i) : SV_Target
{
    float r = length(i.P);
    if (i.About.z == 0) return (smoothstep(1, 0.35, r) * i.About.y).xxxx;

    // All six arms are identical and symmetrical.
    const float sixth = 1.0472;
    float a = atan2(i.P.y, i.P.x) + sixth * 6.5;
    a = abs(a - floor(a / sixth) * sixth - sixth / 2);
    float2 p = r * float2(cos(a), sin(a));
    float d = min(distance(p, float2(min(p.x, 1), 0)), min(Branch(p, 0.42, 0.3), Branch(p, 0.7, 0.2)));
    return (saturate((0.055 - d) * i.About.x + 0.5) * i.About.y).xxxx;
}

// The sparks of one blow. The constants are documented in Sparks.cs. Accent: About, Misc: Hit, Ink: colour. Positions are
// relative to Accent.w, from the top left corner.

struct POut
{
    float4 Pos : SV_Position;
    noperspective float2 At : P;     // offset from the centre of the line, in pixels
    noperspective float2 Middle : M; // position in the picture, 0..1
    nointerpolation float4 Look : L; // half of the length and width, strength, flash
};

POut SparksVS(uint id : SV_VertexID)
{
    uint one = id / 6, corner = id % 6, number = one + (uint)Misc.z;
    float2 q = float2(corner == 1 || corner == 2 || corner == 4 ? 1 : -1, corner >= 2 && corner != 3 ? 1 : -1);
    float t = Accent.x;
    float2 hit = Misc.xy / Accent.w, middle = hit, along = float2(1, 0);
    float4 look = float4(0, 0.32 * Accent.w, exp(-t * 11), 1);

    if (one > 0)
    {
        float angle = -3.14159 * (0.02 + (Misc.w > 0 ? 2 : 0.96) * Random(number, 1)), speed = 0.3 + 1.3 * pow(Random(number, 2), 1.5);
        float life = 0.45 + 0.85 * Random(number, 3), before = max(0, t - 0.05);
        float2 way = speed * float2(cos(angle), sin(angle));
        float2 from = hit + way * before + float2(0, 0.75 * before * before), to = hit + way * t + float2(0, 0.75 * t * t);
        middle = (from + to) / 2;
        along = normalize(to - from + float2(1e-5, 0));
        look = float4(distance(from, to) / 2 * Accent.w, 0.6 + 0.9 * Random(number, 4), t < life ? 1 - t * t / (life * life) : 0, 0);
    }

    // Margin for the glow around a spark.
    float room = look.w > 0 ? look.y : 9;
    float2 at = q * (float2(look.x, 0) + room) * step(0.001, look.z);
    float2 p = middle * Accent.w + along * at.x + float2(-along.y, along.x) * at.y;
    POut o;
    o.At = at;
    o.Middle = p / Accent.yz;
    o.Look = look;
    o.Pos = float4(o.Middle.x * 2 - 1, 1 - o.Middle.y * 2, 0, 1);
    return o;
}

float4 SparksPS(POut i) : SV_Target
{
    // Fades out towards the edge of the picture.
    float2 edge = smoothstep(0, 0.08, min(i.Middle, 1 - i.Middle));
    float strength = i.Look.z * edge.x * edge.y;

    if (i.Look.w > 0)
    {
        float r = length(i.At) / i.Look.y;
        float3 light = lerp(float3(0.96, 0.98, 1), float3(0.5, 0.72, 1), smoothstep(0, 0.25, r));
        float k = strength * lerp(0.67 * smoothstep(1, 0.18, r), 1, smoothstep(0.18, 0, r));
        return float4(light * k, k);
    }

    float d = length(float2(max(abs(i.At.x) - i.Look.x, 0), i.At.y));
    float core = saturate(i.Look.y + 0.5 - d), glow = 0.4 * exp(-d * d / 9) * smoothstep(9, 6, d);
    float a = strength * max(core, glow);
    return float4(lerp(float3(0.35, 0.64, 1), Ink.rgb, core) * a, a);
}

// Hammer. The constants are documented in Hammer.cs. Accent: Place, Misc: Swing, Ink: Before, Button.xy: picture size.
// The shape is a distance function, along which every pixel follows its ray. Lengths are relative to the height of the
// head: the middle of its face is the origin, the head points along y and the handle along x.

// In pixels.
struct HOut { float4 Pos : SV_Position; noperspective float2 At : A; };

HOut HammerVS(uint id : SV_VertexID)
{
    HOut o;
    float2 at = float2(id & 1, id >> 1);
    o.At = at * Button.xy;
    o.Pos = float4(at.x * 2 - 1, 1 - at.y * 2, 0, 1);
    return o;
}

// Distance of the camera, relative to Accent.z.
static const float HammerEye = 2.2 * 1.5;
static const float HammerYaw = 0.62, HammerPitch = 0.24;
// The end of the handle and the pivot.
static const float2 Grip = float2(2.25, 0.6);
// Glow of the metal below.
static const float3 HotGlow = float3(0.1, 0.5, 2.2);
// Current angle.
static float Swung;

float2 Turned(float2 p, float angle)
{
    float c = cos(angle), s = sin(angle);
    return float2(c * p.x - s * p.y, s * p.x + c * p.y);
}

float3 ToHammer(float3 d, float2 pivot)
{
    d.yz = Turned(d.yz, -HammerPitch);
    d.xz = Turned(d.xz, -HammerYaw);
    d.xy = Turned(d.xy - pivot, Swung) + pivot;
    return d;
}

float3 FromHammer(float3 d)
{
    d.xy = Turned(d.xy, -Swung);
    d.xz = Turned(d.xz, HammerYaw);
    d.yz = Turned(d.yz, HammerPitch);
    return d;
}

float Rounded(float2 q, float r) { return min(max(q.x, q.y) + r, 0) + length(max(q + r, 0)) - r; }

// A steel block with chamfered edges: the face, a neck, the cheeks around the handle and a wedge at the other end.
float HammerHead(float3 p)
{
    float neck = smoothstep(0.24, 0.36, p.y) * smoothstep(0.52, 0.42, p.y);
    float wedge = max(p.y - 0.76, 0) / 0.36;
    float2 size = float2(lerp(0.29, 0.255, smoothstep(0.3, 0.45, p.y)) - 0.07 * neck - 0.19 * wedge, 0.285 - 0.075 * neck);
    float2 q = abs(p.xz) - size;
    float cut = 0.1 * (1 - 0.75 * wedge);
    float side = max(Rounded(q, 0.02), (q.x + q.y + cut) * 0.7071);
    // The face is slightly round.
    float dome = 0.3125 * dot(p.xz, p.xz);
    return Rounded(float2(side, max(dome - p.y, p.y - 1.12)), 0.035);
}

float HammerHandle(float3 p)
{
    float along = clamp(p.x / Grip.x, -0.13, 1);
    float thick = 0.082 + 0.03 * smoothstep(0.35, 0.8, along) - 0.022 * smoothstep(0.8, 0.93, along) + 0.03 * smoothstep(0.92, 1, along);
    float2 q = float2(p.y - Grip.y + 0.05 * sin(along * 3.1), p.z * 1.3);
    return Rounded(float2(length(q) - thick, abs(p.x - 0.5 * Grip.x + 0.16) - 0.5 * Grip.x - 0.16), 0.05);
}

float HammerShape(float3 p) { return min(HammerHead(p), HammerHandle(p)); }

float3 HammerNormal(float3 p)
{
    // The four corners of a tetrahedron.
    const float2 e = float2(0.004, -0.004);
    return normalize(e.xyy * HammerShape(p + e.xyy) + e.yyx * HammerShape(p + e.yyx) + e.yxy * HammerShape(p + e.yxy) + e.xxx * HammerShape(p + e.xxx));
}

float Random3(float3 cell)
{
    cell = frac(cell * float3(0.1031, 0.1030, 0.0973));
    cell += dot(cell, cell.yzx + 33.33);
    return frac((cell.x + cell.y) * cell.z);
}

float Noise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    const float2 o = float2(0, 1);
    float4 near = float4(Random3(i), Random3(i + o.yxx), Random3(i + o.xyx), Random3(i + o.yyx));
    float4 far = float4(Random3(i + o.xxy), Random3(i + o.yxy), Random3(i + o.xyy), Random3(i + o.yyy));
    float4 all = lerp(near, far, f.z);
    return lerp(lerp(all.x, all.y, f.x), lerp(all.z, all.w, f.x), f.y);
}

// A simpler version of the studio: a lamp above and a strip at each side.
float3 HammerStudio(float3 d, float rough)
{
    float s = lerp(0.05, 0.6, rough);
    float3 c = lerp(float3(0.05, 0.055, 0.07), float3(0.42, 0.44, 0.5), smoothstep(-0.6, 1, d.y * 0.7 + d.z * 0.5));
    float3 lamps = 3.2 * smoothstep(0.86 - s, 0.88 + s * 0.3, dot(d, normalize(float3(-0.25, 0.8, 0.55))));
    lamps += float3(1.6, 1.75, 1.95) * smoothstep(0.84 - s, 0.86 + s * 0.4, dot(d, normalize(float3(0.95, 0.12, 0.25))));
    lamps += float3(1.3, 1.35, 1.45) * smoothstep(0.84 - s, 0.86 + s * 0.4, dot(d, normalize(float3(-0.95, -0.1, 0.2))));
    return c + lamps / (1 + 2 * s);
}

// p: on the surface. way: of the ray, not rotated.
float3 HammerColor(float3 p, float3 way, float heat)
{
    float3 own = HammerNormal(p);
    // Darker where the handle enters the head.
    float open = saturate(0.25 + 0.75 * HammerShape(p + own * 0.12) / 0.12);
    float fromBelow = exp(-max(p.y, 0) * 2.4) * heat;
    float3 color;

    if (HammerHandle(p) < HammerHead(p))
    {
        float rings = Noise3(float3(p.x * 1.6, p.y * 26, p.z * 26)) * 0.6 + Noise3(float3(p.x * 5, p.yz * 70)) * 0.4;
        float3 n = FromHammer(own), wood = lerp(float3(0.030, 0.026, 0.025), float3(0.115, 0.092, 0.080), rings);
        float lit = 0.35 + 1.5 * pow(saturate(dot(n, normalize(float3(-0.3, 0.8, 0.6)))), 1.3);
        color = wood * lit + HammerStudio(reflect(way, n), 0.55) * (0.025 + 0.2 * pow(saturate(1 + dot(n, way)), 5));
        color += wood * HotGlow * max(0.4 - n.y * 0.6, 0) * fromBelow;
    }
    else
    {
        // Dents, and fine lines on the face.
        float3 dents = float3(Noise3(p * 9), Noise3(p * 9 + 7), Noise3(p * 9 + 13)) - 0.5;
        float lines = Noise3(float3(p.x * 12, p.y * 160, p.z * 12)) - 0.5;
        float bright = smoothstep(0.3, 0.2, p.y);
        // Edges, where the other side is near.
        float worn = smoothstep(0.012, 0.05, 0.06 + HammerHead(p - own * 0.06));
        float3 n = FromHammer(normalize(own + dents * lerp(0.16, 0.04, bright) + float3(0, lines * 0.05, 0)));
        float rough = lerp(0.5, 0.26, bright) + 0.2 * (Noise3(p * 22) - 0.5);
        float3 metal = lerp(float3(0.20, 0.215, 0.25), float3(0.62, 0.65, 0.70), max(bright, worn * 0.8));
        color = lerp(metal, 0.9, 0.6 * pow(saturate(1 + dot(n, way)), 5)) * HammerStudio(reflect(way, n), saturate(rough));
        color += metal * HotGlow * (max(-n.y, 0) * 1.6 + 0.35) * fromBelow;
        // The face itself gets hot.
        color += HotGlow * exp(-max(p.y, 0) * 16) * heat * 0.6;
    }

    color *= open;
    return pow(saturate(color * (1 + color * 0.12) / (1 + color * 0.30)), 1 / 2.2);
}

// One exposure. at: from the hit, up is positive, relative to Accent.z.
float4 HammerSeen(float2 at, float heat)
{
    float3 eye = ToHammer(float3(0, 0, HammerEye) / Accent.w, Grip);
    float3 way = normalize(float3(at, -HammerEye)), inside = ToHammer(way, 0);

    // Skip rays that miss a sphere around the hammer.
    float3 middle = eye - float3(1, 0.58, 0);
    float b = dot(middle, inside), d = b * b - dot(middle, middle) + 1.75 * 1.75;
    if (d < 0) return 0;

    float t = -b - sqrt(d), end = -b + sqrt(d);
    // Width at a distance of 1.
    float pixel = 1 / (Accent.z * HammerEye);
    // In pixels, for soft edges.
    float nearest = 1000, best = t;
    [loop] for (int i = 0; i < 90 && t < end; i++)
    {
        float away = HammerShape(eye + inside * t), pixels = away / (pixel * t);
        if (pixels < nearest)
        {
            nearest = pixels;
            best = t;
        }
        if (pixels < 0.1) break;
        t += away * 0.75;
    }

    float alpha = saturate(1 - nearest);
    if (alpha <= 0) return 0;
    return float4(HammerColor(eye + inside * best, way, heat) * alpha, alpha);
}

float4 HammerPS(HOut i) : SV_Target
{
    float4 sum = 0;
    int count = (int)Misc.w;
    [loop] for (int n = 0; n < count; n++)
    {
        float part = n / (float)count;
        Swung = lerp(Misc.x, Ink.z, part);
        float2 at = (i.At - lerp(Accent.xy, Ink.xy, part)) / Accent.z;
        sum += HammerSeen(float2(at.x, -at.y), Misc.y);
    }
    // Fades out like the sparks.
    float2 middle = i.At / Button.xy, edge = smoothstep(0, 0.08, min(middle, 1 - middle));
    return sum / count * Misc.z * edge.x * edge.y;
}

// Final pass

// Box filter for a picture up to twice as large. Accent = colour and opacity of the veil.
float4 ShrinkPS(FOut i) : SV_Target
{
    float2 q = fwidth(i.Uv) / 4;
    float4 c = (Big.SampleLevel(Smooth, i.Uv - q, 0) + Big.SampleLevel(Smooth, i.Uv + float2(q.x, -q.y), 0) + Big.SampleLevel(Smooth, i.Uv + float2(-q.x, q.y), 0) + Big.SampleLevel(Smooth, i.Uv + q, 0)) / 4;
    c.rgb = lerp(c.rgb, Accent.rgb * c.a, Accent.a);
    // Stronger dithering of the colour, because the shadow has only a few steps on a dark page.
    float soft = c.a < 0.996 ? smoothstep(0, 4.0 / 255, c.a) : 0;
    c += float4((2 * Grain(i.Pos.xy)).xxx, Grain(i.Pos.xy + 37)) * soft;
    // Premultiplied colour must not exceed alpha outside of the outline.
    return saturate(float4(min(c.rgb, c.a), c.a));
}

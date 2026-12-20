// The moving lights of Zaffre.UI.MsdfText. p is the place on the canvas (canvas pixels), so the pattern goes on from one character to the next.
// Every movement is a sine that repeats a whole number of times in EFFECT_PERIOD. So it loops without a jump, and the time never grows large.
#ifndef ZAFFRE_MSDFEFFECTS_INCLUDED
#define ZAFFRE_MSDFEFFECTS_INCLUDED

#define EFFECT_PERIOD 8.0
#define EFFECT_TURN 6.2831853

// Set by MsdfText.EffectTime (global). x time in seconds, y 1 to use it instead of the time of the game
float4 _MsdfEffectTime;

// 0 to 2 pi over one period
float EffectPhase()
{
    return frac((_MsdfEffectTime.y > 0.5 ? _MsdfEffectTime.x : _Time.y) / EFFECT_PERIOD) * EFFECT_TURN;
}

// Colors below are written as they look on the screen (sRGB)
half3 EffectColor(half3 c)
{
#ifdef UNITY_COLORSPACE_GAMMA
    return c;
#else
    return GammaToLinearSpace(c);
#endif
}

// ---- Aurora ----

// Waves that bend each other, 0 to 1. Wide along the text, and leaning as they go up
float AuroraFlow(float2 p, float t)
{
    float2 q = p * 0.0030;
    q.x += 0.45 * sin(q.y * 2.1 + t);
    q.y += 0.30 * sin(q.x * 1.7 - t);
    return 0.5 + 0.5 * sin(q.x * 2.1 + q.y * 1.5 + t + 0.9 * sin(q.x * 1.3 - t));
}

// Green to blue to violet to pink
half3 AuroraColor(float flow)
{
    half3 c = lerp(half3(0.10, 1.00, 0.55), half3(0.10, 0.80, 1.00), smoothstep(0.00, 0.40, flow));
    c = lerp(c, half3(0.48, 0.36, 1.00), smoothstep(0.35, 0.75, flow));
    return lerp(c, half3(1.00, 0.36, 0.80), smoothstep(0.75, 1.00, flow));
}

// Inside a glow the text is a pale version of it, so that it stays easy to read. Without one it has the full color
half3 AuroraFace(float2 p, bool full)
{
    return EffectColor(lerp(half3(1.0, 1.0, 1.0), AuroraColor(AuroraFlow(p, EffectPhase())), full ? 1.0 : 0.42));
}

// near: 1 at the edge of the character, 0 at the end of the glow. Returns the color and how much of it
half4 AuroraGlow(float2 p, half near)
{
    float t = EffectPhase();
    // Rays that lean and drift: the glow reaches further in some places than in others
    float x = p.x - p.y * 0.35;
    float rays = 0.5 + 0.30 * sin(x * 0.021 + 1.3 * sin(x * 0.009 - t) + t) + 0.20 * sin(x * 0.052 - 2.0 * t);
    half a = pow(near, lerp(3.6, 1.7, rays));
    return half4(EffectColor(AuroraColor(AuroraFlow(p, t))), a * lerp(0.7, 1.0, rays));
}

// ---- Hologram ----

// Fine lines that move up, 0 to 1. They fade out where they would be thinner than a pixel (pixel: canvas pixels in one screen pixel)
half HologramLines(float2 p, float t, float pixel)
{
    const float period = 6.0;
    half lines = 0.5 + 0.5 * sin(p.y / period * EFFECT_TURN - 16.0 * t);
    return lerp(0.5, lines, saturate(period / max(pixel, 1e-4) - 2.0));
}

// Cyan that shifts to violet and pink, as foil does
half3 HologramColor(float2 p, float t)
{
    float shift = 0.5 + 0.5 * sin(p.x * 0.011 + p.y * 0.019 + t + 0.8 * sin(p.x * 0.006 - t));
    half3 c = lerp(half3(0.20, 0.95, 1.00), half3(0.45, 0.55, 1.00), smoothstep(0.25, 0.65, shift));
    return lerp(c, half3(1.00, 0.45, 0.95), smoothstep(0.65, 1.0, shift));
}

half HologramFlicker(float t)
{
    return 0.93 + 0.04 * sin(23.0 * t) + 0.03 * sin(57.0 * t);
}

// rim: 1 at the edge, 0 inside
half4 HologramFace(float2 p, half rim, float pixel)
{
    float t = EffectPhase();
    // A bright band passes over it once in a period
    float sweep = sin((p.x * 0.35 + p.y) * 0.006 - t);
    half3 c = lerp(HologramColor(p, t), half3(1.0, 1.0, 1.0), saturate(0.75 * rim + 0.6 * smoothstep(0.94, 1.0, sweep)));
    half a = lerp(0.42, 0.80, HologramLines(p, t, pixel));
    return half4(EffectColor(c), lerp(a, 1.0, rim) * HologramFlicker(t));
}

half4 HologramGlow(float2 p, half near, float pixel)
{
    float t = EffectPhase();
    return half4(EffectColor(HologramColor(p, t)), near * near * lerp(0.45, 0.95, HologramLines(p, t, pixel)) * HologramFlicker(t));
}

#endif

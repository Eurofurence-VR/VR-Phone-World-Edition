// MIT License
//
// Copyright (c) 2026 Cyrus Otter
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

Shader "OTT Labs/Unlit/VR Phone UI Pixel Mix Cyberpunk Glitch PC"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _Tint ("Tint (RGB)", Color) = (1,1,1,1)

        _FlickerStrength ("Flicker Strength", Range(0,1)) = 0.2
        _FlickerSpeed ("Flicker Speed", Range(0,20)) = 6

        _ScanlineEnable ("Scanlines Enable", Float) = 1
        _ScanlineStrength ("Scanlines Strength", Range(0,1)) = 0.25
        _ScanlineDensity ("Scanlines Density", Range(50,1200)) = 320
        _ScanlineSpeed ("Scanlines Speed", Range(0,10)) = 1.2

        _NoiseEnable ("Noise Enable", Float) = 1
        _NoiseStrength ("Noise Strength", Range(0,1)) = 0.08
        _NoiseScale ("Noise Scale", Range(1,500)) = 120

        _VignetteEnable ("Vignette Enable", Float) = 1
        _VignetteStrength ("Vignette Strength", Range(0,1)) = 0.3
        _VignetteSoftness ("Vignette Softness", Range(0.01,1)) = 0.35

        // ───────── CRT pixel mixing ─────────
        _CrtMixEnable ("CRT Pixel Mix Enable", Float) = 1
        _CrtMixStrength ("CRT Pixel Mix Strength", Range(0,1)) = 0.55
        _CrtMixRadius ("CRT Mix Radius (pixels)", Range(0,3)) = 1.25
        _CrtMixLumaBias ("CRT Mix Luma Bias", Range(0,2)) = 0.75

        // ───────── Phosphor mask ─────────
        _PhosphorEnable ("Phosphor Mask Enable", Float) = 1
        _PhosphorStrength ("Phosphor Strength", Range(0,1)) = 0.25
        _PhosphorScale ("Phosphor Scale", Range(50,1200)) = 320

        // ───────── Anti-moiré / distance fade for high-frequency patterns ─────────
        _AntiMoire ("Anti-Moire Strength", Range(0,3)) = 1.0
        _AntiMoireFloor ("Anti-Moire Floor", Range(0,1)) = 0.0

        // ───────── Cyberpunk line glitch ─────────
        _GlitchEnable ("Line Glitch Enable", Float) = 1
        _GlitchStrength ("Line Glitch Strength", Range(0,1)) = 0.35
        _GlitchSpeed ("Glitch Speed", Range(0,30)) = 10
        _GlitchLineDensity ("Glitch Line Density", Range(10,1200)) = 220
        _GlitchChance ("Glitch Chance", Range(0,1)) = 0.25
        _GlitchMaxOffset ("Glitch Max Offset (pixels)", Range(0,50)) = 12
        _GlitchRgbSplit ("Glitch RGB Split (pixels)", Range(0,10)) = 2
        _GlitchColorize ("Glitch Colorize", Range(0,1)) = 0.35
        _GlitchBarStrength ("Glitch Bar Strength", Range(0,1)) = 0.45
        _GlitchBarWidth ("Glitch Bar Width (UV)", Range(0.005,0.4)) = 0.12
        _GlitchClamp ("Glitch Clamp To Sprite", Float) = 1

        // ───────── Invert rect (button animation) ─────────
        _InvertEnable ("Invert Enable", Float) = 0
        _InvertRect ("Invert Rect (xMin yMin xMax yMax UV)", Vector) = (0,0,1,1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }

        Cull Back
        ZWrite On
        ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma warning(default : 3206)
            #pragma multi_compile_instancing
            #pragma skip_variants DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED SHADOWS_SHADOWMASK
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;

            half4 _Tint;

            half _FlickerStrength;
            half _FlickerSpeed;

            half _ScanlineEnable;
            half _ScanlineStrength;
            half _ScanlineDensity;
            half _ScanlineSpeed;

            half _NoiseEnable;
            half _NoiseStrength;
            half _NoiseScale;

            half _VignetteEnable;
            half _VignetteStrength;
            half _VignetteSoftness;

            half _CrtMixEnable;
            half _CrtMixStrength;
            half _CrtMixRadius;
            half _CrtMixLumaBias;

            half _PhosphorEnable;
            half _PhosphorStrength;
            half _PhosphorScale;

            half _AntiMoire;
            half _AntiMoireFloor;

            half _GlitchEnable;
            half _GlitchStrength;
            half _GlitchSpeed;
            half _GlitchLineDensity;
            half _GlitchChance;
            half _GlitchMaxOffset;
            half _GlitchRgbSplit;
            half _GlitchColorize;
            half _GlitchBarStrength;
            half _GlitchBarWidth;
            half _GlitchClamp;

            half _InvertEnable;
            half4 _InvertRect;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half2 uv  : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = (half2)v.uv;
                return o;
            }

            half hash21(half2 p)
            {
                p = frac(p * half2(123.34h, 456.21h));
                p += dot(p, p + 45.32h);
                return frac(p.x * p.y);
            }

            half2 AtlasUV(half2 localUV)
            {
                return localUV * (half2)_MainTex_ST.xy + (half2)_MainTex_ST.zw;
            }

            half4 SampleAtlasUV(half2 atlasUV)
            {
                return (half4)tex2D(_MainTex, atlasUV);
            }

            half Luma(half3 c)
            {
                return dot(c, half3(0.2126h, 0.7152h, 0.0722h));
            }

            half AntiMoireFactor(half duv)
            {
                float k = max(0.000001, (float)duv);
                float thresh = 0.002 * (float)_AntiMoire;
                float f = 1.0 - smoothstep(thresh, thresh * 4.0, k);
                return (half)lerp((float)_AntiMoireFloor, 1.0, saturate(f));
            }

            half3 CrtPixelMix_AtlasUV(half2 atlasUV, half3 centerRgb, half moireFactor)
            {
                half dx = (half)_MainTex_TexelSize.x * max(0.0h, _CrtMixRadius) * lerp(0.35h, 1.0h, moireFactor);

                half3 c1 = SampleAtlasUV(atlasUV + half2(-dx, 0)).rgb;
                half3 c2 = SampleAtlasUV(atlasUV + half2( dx, 0)).rgb;
                half3 hMix = centerRgb * 0.6h + (c1 + c2) * 0.2h;

                half amt = _CrtMixStrength * saturate(Luma(centerRgb) * _CrtMixLumaBias) * lerp(0.65h, 1.0h, moireFactor);
                return lerp(centerRgb, hMix, amt);
            }

            half3 PhosphorMask(half2 localUV, half strength)
            {
                half tri = frac(localUV.x * _PhosphorScale / 3.0h) * 3.0h;
                half r = saturate(1.0h - abs(tri - 0.5h));
                half g = saturate(1.0h - abs(tri - 1.5h));
                half b = saturate(1.0h - abs(tri - 2.5h));
                return lerp(half3(1,1,1), half3(r, g, b) * 1.15h, strength);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half2 localUV = saturate(i.uv);
                half t = (half)frac(_Time.y);

                float2 duv_dx = ddx((float2)localUV);
                float2 duv_dy = ddy((float2)localUV);
                half duv = (half)max(length(duv_dx), length(duv_dy));

                half moire = AntiMoireFactor(duv);

                // ─── Glitch ───
                // tk is computed independently of t so that the 1-second frac(_Time.y)
                // reset does not simultaneously snap all glitch lines every second.
                // Float arithmetic gives a 64-state cycle (64/_GlitchSpeed seconds),
                // and tk stays within [0,63] so tk * 456.21h never overflows half.
                half tk        = (half)floor(frac(_Time.y * (float)_GlitchSpeed / 64.0) * 64.0);
                half glitchMask = 0.0h;
                half lineId    = 0.0h;
                half rgbDir    = 0.0h;
                half ln        = 0.0h;
                half3 gcol     = half3(0.0h, 0.0h, 0.0h);

                half2 atlasUV = AtlasUV(localUV);

                UNITY_BRANCH
                if (_GlitchEnable > 0.5h && _GlitchStrength > 0.001h)
                {
                    lineId = floor(localUV.y * _GlitchLineDensity);

                    half r0 = hash21(half2(lineId + 13.1h, tk));
                    half active = step(1.0h - _GlitchChance, r0);
                    half dir0 = (hash21(half2(lineId + 77.7h, tk + 3.0h)) - 0.5h) * 2.0h;
                    half offAtlas = dir0 * _GlitchMaxOffset * r0 * (half)_MainTex_TexelSize.x;

                    half barPos = hash21(half2(tk, 4.12h));
                    half barW = _GlitchBarWidth * (0.65h + hash21(half2(tk, 5.77h)) * 0.7h);
                    half barMask = saturate(
                        (half)smoothstep(barPos - barW, barPos, localUV.y) -
                        (half)smoothstep(barPos, barPos + barW, localUV.y)
                    );
                    half barDir = (hash21(half2(tk, 6.91h)) - 0.5h) * 2.0h;
                    half barOffAtlas = barDir * _GlitchMaxOffset * 1.2h * (half)_MainTex_TexelSize.x;

                    half lineMask = active * r0;
                    half barAmt   = barMask * _GlitchBarStrength;
                    glitchMask    = saturate(max(lineMask, barAmt) * _GlitchStrength) * moire;

                    atlasUV.x += (offAtlas * lineMask + barOffAtlas * barAmt) * glitchMask;
                    atlasUV.y += (hash21(half2(tk + 9.2h, lineId + 1.7h)) - 0.5h) * 2.0h
                                 * (half)_MainTex_TexelSize.y * 0.75h * glitchMask;

                    // GlitchClamp nested here - avoids a separate top-level branch
                    UNITY_BRANCH
                    if (_GlitchClamp > 0.5h)
                    {
                        half2 minUV = (half2)_MainTex_ST.zw;
                        half2 maxUV = minUV + (half2)_MainTex_ST.xy;
                        half2 px    = (half2)_MainTex_TexelSize.xy;
                        atlasUV     = clamp(atlasUV, minUV + px, maxUV - px);
                    }

                    // Precompute block-3 values while lineId and tk are in registers,
                    // avoiding a second branch entry and hash21 re-evaluations.
                    rgbDir = (hash21(half2(tk + 2.1h, lineId + 8.3h)) - 0.5h) * 2.0h;
                    ln     = hash21(half2(lineId * 0.17h, tk * 0.91h));
                    gcol   = half3(
                        hash21(half2(tk, 7.1h)),
                        hash21(half2(tk, 8.2h)),
                        hash21(half2(tk, 9.3h))
                    );
                }

                half4 col = SampleAtlasUV(atlasUV);
                col.rgb *= _Tint.rgb;

                UNITY_BRANCH
                if (_CrtMixEnable > 0.5h)
                {
                    col.rgb = CrtPixelMix_AtlasUV(atlasUV, col.rgb, moire);
                }

                UNITY_BRANCH
                if (_GlitchEnable > 0.5h && _GlitchStrength > 0.001h)
                {
                    half rgbOff = rgbDir * (_GlitchRgbSplit * (half)_MainTex_TexelSize.x) * glitchMask;

                    // Skip the two RGB-split samples when no lines are active.
                    // Glitch lines are horizontal so warp divergence here is minimal.
                    UNITY_BRANCH
                    if (glitchMask > 0.001h)
                    {
                        half rch = SampleAtlasUV(atlasUV + half2(rgbOff, 0)).r;
                        half bch = SampleAtlasUV(atlasUV - half2(rgbOff, 0)).b;
                        col.rgb  = half3(rch, col.g, bch);
                    }

                    col.rgb += (gcol - 0.5h) * (0.35h * _GlitchColorize * glitchMask);
                    col.rgb += (ln   - 0.5h) * (0.25h * glitchMask);
                }

                // Phosphor
                UNITY_BRANCH
                if (_PhosphorEnable > 0.5h)
                {
                    col.rgb *= PhosphorMask(localUV, _PhosphorStrength * moire);
                }

                // Flicker
                UNITY_BRANCH
                if (_FlickerStrength > 0.001h)
                    col.rgb *= lerp(1.0h, hash21(half2(t * _FlickerSpeed, 7.13h)), _FlickerStrength);

                // Scanlines
                UNITY_BRANCH
                if (_ScanlineEnable > 0.5h)
                {
                    half safeMax = (half)(0.5 / max((float)duv, 1e-6));
                    half effDensity = min(_ScanlineDensity, safeMax);

                    half phase = frac(localUV.y * effDensity + t * _ScanlineSpeed);
                    half scan = abs(phase - 0.5h) * 2.0h;

                    col.rgb *= lerp(1.0h, scan, _ScanlineStrength * moire);
                }

                // Noise
                UNITY_BRANCH
                if (_NoiseEnable > 0.5h)
                {
                    half n = hash21((half2)frac(float2(localUV) * (float)_NoiseScale + float2((float)t * 13.1, (float)t * 7.7)));
                    col.rgb += (n - 0.5h) * _NoiseStrength;
                }

                // Vignette
                UNITY_BRANCH
                if (_VignetteEnable > 0.5h)
                {
                    half2 p = (localUV - 0.5h) * 2.0h;
                    half r2 = dot(p, p);
                    half v = 1.0h - smoothstep(1.0h - _VignetteSoftness, 1.0h, r2);
                    col.rgb *= lerp(1.0h, v, _VignetteStrength);
                }

                // Invert rect
                UNITY_BRANCH
                if (_InvertEnable > 0.5h)
                {
                    bool inRect = localUV.x >= _InvertRect.x && localUV.x <= _InvertRect.z &&
                                  localUV.y >= _InvertRect.y && localUV.y <= _InvertRect.w;
                    col.rgb = inRect ? 1.0h - col.rgb : col.rgb;
                }

                return fixed4(col.rgb, 1.0);
            }
            ENDCG
        }
    }

    Fallback "Unlit/Texture"
}

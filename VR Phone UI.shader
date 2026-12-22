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

Shader "Unlit/VR Phone UI"
{
    Properties
    {
        // --- Background ---
        _BgTex  ("Background Texture", 2D) = "black" {}
        _BgTint ("Background Tint", Color) = (1,1,1,1)

        // --- Atlases (8x8 by default) ---
        [NoScaleOffset]_IconAtlas ("Icon Atlas (8x8)", 2D) = "white" {}
        [NoScaleOffset]_UiAtlas   ("UI Atlas (8x8)", 2D) = "white" {}
        _IconAtlasTint ("Icon Atlas Global Tint", Color) = (1,1,1,1)
        _UiAtlasTint   ("UI Atlas Global Tint",   Color) = (1,1,1,1)
        _GridSize      ("Atlas Grid Size (N for NxN)", Float) = 8

        // --- Layout of the whole canvas in normalized (0..1) ---
        _CanvasPadXY   ("Canvas Padding XY", Vector) = (0.04, 0.04, 0, 0)
        _CanvasScale   ("Canvas Scale (uniform)", Float) = 1

        // --- Sprite arrays (up to MAX_SPRITES = 24) ---
        // Each rect is x,y,w,h in canvas space (0..1)
        // Kind: 0 = UI atlas tile, 1 = Icon atlas tile
        // Index: tile index in the NxN atlas (0..N*N-1)
        // Order: higher draws on top
        // Tint: per-sprite multiplicative tint (rgba)
        // NOTE: set unused sprite widths to <=0 to skip them.
        _SpriteRect   ("Rects[x,y,w,h] x24",   Vector) = (0,0,0,0)
        _SpriteIndex  ("Index x24",            Float)  = 0
        _SpriteKind   ("Kind(0=UI,1=Icon) x24",Float)  = 0
        _SpriteOrder  ("Z-Order x24",          Float)  = 0
        _SpriteTint   ("Tint x24",             Color)  = (1,1,1,1)

        // --- Screen FX: CRT / broken LCD ---
        _FlickerAmount   ("Flicker Amount (0..1)", Float) = 0.0
        _ScanlineAmount  ("Scanline Amount (0..1)", Float) = 0.2
        _ScanlineDensity ("Scanlines per screen height", Float) = 480
        _JitterAmount    ("Horizontal Jitter (0..2px)", Float) = 0.0
        _NoiseAmount     ("Pixel Noise (0..1)", Float) = 0.0
        _Vignette        ("Vignette (0..1)", Float) = 0.1

        // Time driver (set from script; falls back to _Time)
        _TimeOverride    ("Time Override (sec, <0 = use _Time)", Float) = -1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Transparent" }
        LOD 100
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile __ MOBILE_QUALITY

            #include "UnityCG.cginc"

            // ---- Config ----
            #define MAX_SPRITES 64

            sampler2D _BgTex;
            float4    _BgTex_ST;
            float4    _BgTint;

            sampler2D _IconAtlas;
            sampler2D _UiAtlas;
            float4    _IconAtlasTint;
            float4    _UiAtlasTint;
            float     _GridSize;

            float4 _CanvasPadXY; // x=padX, y=padY
            float  _CanvasScale;

            float4 _SpriteRect[MAX_SPRITES]; // x,y,w,h in canvas space
            float  _SpriteIndex[MAX_SPRITES];
            float  _SpriteKind[MAX_SPRITES];
            float  _SpriteOrder[MAX_SPRITES];
            float4 _SpriteTint[MAX_SPRITES];

            float  _FlickerAmount;
            float  _ScanlineAmount;
            float  _ScanlineDensity;
            float  _JitterAmount;
            float  _NoiseAmount;
            float  _Vignette;
            float  _TimeOverride;

            struct appdata {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;  // full-screen uv 0..1
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv  = v.uv;
                return o;
            }

            // Hash helpers for cheap noise
            float hash11(float p) {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }
            float2 hash21(float2 p) {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            // Atlas uv sampling given a tile index in NxN grid
            float4 SampleAtlas(sampler2D atlas, float2 uvLocal, float tileIndex, float gridN)
            {
                // uvLocal is 0..1 within the sprite rectangle
                // Convert tileIndex -> (ix, iy)
                float N = max(1.0, gridN);
                float ix = fmod(tileIndex, N);
                float iy = floor(tileIndex / N);

                float2 tileMin = float2(ix / N, iy / N);
                float2 tileMax = tileMin + (1.0 / N);

                float2 uv = tileMin + uvLocal * (tileMax - tileMin);
                return tex2D(atlas, uv);
            }

            // Optional screen effects
            float4 ApplyScreenFX(float2 uv, float4 col, float time)
            {
                // Scanlines (darken every other line)
                if (_ScanlineAmount > 0.0)
                {
                    float scan = 0.5 + 0.5 * cos(6.28318 * uv.y * _ScanlineDensity);
                    col.rgb *= lerp(1.0, scan, _ScanlineAmount);
                }

                // Flicker (global brightness jitter)
                if (_FlickerAmount > 0.0)
                {
                    float f = hash11(time * 97.123) * 2.0 - 1.0;
                    col.rgb *= 1.0 + _FlickerAmount * (0.04 * f);
                }

                // Vignette
                if (_Vignette > 0.0)
                {
                    float2 d = uv - 0.5;
                    float v = 1.0 - saturate(dot(d, d) * 2.5);
                    col.rgb *= lerp(1.0, v, _Vignette);
                }

                // Tiny white noise
                if (_NoiseAmount > 0.0)
                {
                    float n = hash11(dot(uv, float2(127.1, 311.7)) + time * 41.0);
                    col.rgb = lerp(col.rgb, col.rgb + (n - 0.5) * 0.12, _NoiseAmount);
                }

                return col;
            }

            // Jittered UV (horizontal line shifts)
            float2 JitterUV(float2 uv, float time)
            {
                if (_JitterAmount <= 0.0) return uv;
                float lineSeed = floor(uv.y * _ScanlineDensity + 0.5);
                float j = (hash11(lineSeed + time * 13.37) - 0.5) * 2.0;
                uv.x += j * (_JitterAmount / max(1.0, _ScanlineDensity));
                return uv;
            }

            float4 frag (v2f i) : SV_Target
            {
                // Time
                float t = (_TimeOverride >= 0.0) ? _TimeOverride : _Time.y;

                // Canvas mapping (pad + scale)
                float2 uv = i.uv;
                float2 pad = _CanvasPadXY.xy;
                float s = max(0.001, _CanvasScale);
                float2 canvasUV = (uv - 0.5) / s + 0.5;      // scale around center
                canvasUV = lerp(float2(0.0,0.0) + pad, float2(1.0,1.0) - pad, canvasUV);

                // Background
                float2 bgUV = JitterUV(i.uv, t);
                float4 outCol = tex2D(_BgTex, TRANSFORM_TEX(bgUV, _BgTex)) * _BgTint;

                // Sprite painter’s algorithm: keep top-most (highest order) visible pixel
                float bestOrder = -1e9;
                float4 bestCol = outCol;

                // Fixed upper-bound loop (mobile-friendly)
                [unroll]
                for (int k = 0; k < MAX_SPRITES; k++)
                {
                    float4 r = _SpriteRect[k];   // x,y,w,h
                    if (r.z <= 0.0 || r.w <= 0.0) continue; // skip

                    // Inside check
                    float2 p = (canvasUV - r.xy) / r.zw;
                    bool inside = (p.x >= 0.0 && p.x <= 1.0 && p.y >= 0.0 && p.y <= 1.0);
                    if (!inside) continue;

                    // Select atlas
                    float kind = _SpriteKind[k];
                    float tile = _SpriteIndex[k];
                    float4 src = (kind < 0.5)
                        ? SampleAtlas(_UiAtlas,   p, tile, _GridSize) * _UiAtlasTint
                        : SampleAtlas(_IconAtlas, p, tile, _GridSize) * _IconAtlasTint;

                    // If pixel visible, blend over background but only if this sprite is top-most here
                    float a = src.a * _SpriteTint[k].a;
                    if (a > 0.001)
                    {
                        float ord = _SpriteOrder[k];
                        if (ord >= bestOrder)
                        {
                            float4 col = src * _SpriteTint[k];
                            // Premultiplied over current outCol (kept in bestCol)
                            bestCol.rgb = lerp(bestCol.rgb, col.rgb, a);
                            bestCol.a   = saturate(bestCol.a + a - bestCol.a * a);
                            bestOrder   = ord;
                        }
                    }
                }

                // Screen FX on final color
                bestCol = ApplyScreenFX(i.uv, bestCol, t);
                return bestCol;
            }
            ENDCG
        }
    }
    FallBack Off
}

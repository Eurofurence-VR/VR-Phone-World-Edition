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

Shader "OTT Labs/Unlit/VR Phone UI Pixel Mix Lite PC"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _Tint ("Tint (RGB)", Color) = (1,1,1,1)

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

            half _CrtMixEnable;
            half _CrtMixStrength;
            half _CrtMixRadius;
            half _CrtMixLumaBias;

            half _PhosphorEnable;
            half _PhosphorStrength;
            half _PhosphorScale;

            half _AntiMoire;
            half _AntiMoireFloor;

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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // Address path stays float: a mediump varying is fp16 on the gles3 path, which
            // quantizes the atlas sample position to a fraction of a texel. Colour stays half.
            float2 AtlasUV(float2 localUV)
            {
                return localUV * _MainTex_ST.xy + _MainTex_ST.zw;
            }

            half4 SampleAtlasUV(float2 atlasUV)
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

            half3 CrtPixelMix_AtlasUV(float2 atlasUV, half3 centerRgb, half moireFactor)
            {
                float dx = _MainTex_TexelSize.x * max(0.0h, _CrtMixRadius) * lerp(0.35h, 1.0h, moireFactor);

                half3 c1 = SampleAtlasUV(atlasUV + float2(-dx, 0)).rgb;
                half3 c2 = SampleAtlasUV(atlasUV + float2( dx, 0)).rgb;
                half3 hMix = centerRgb * 0.6h + (c1 + c2) * 0.2h;

                half amt = _CrtMixStrength * saturate(Luma(centerRgb) * _CrtMixLumaBias) * lerp(0.65h, 1.0h, moireFactor);
                return lerp(centerRgb, hMix, amt);
            }

            half3 PhosphorMask(float2 localUV, half strength)
            {
                half tri = (half)(frac(localUV.x * (float)_PhosphorScale / 3.0) * 3.0);
                half r = saturate(1.0h - abs(tri - 0.5h));
                half g = saturate(1.0h - abs(tri - 1.5h));
                half b = saturate(1.0h - abs(tri - 2.5h));
                return lerp(half3(1,1,1), half3(r, g, b) * 1.15h, strength);
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 localUV = saturate(i.uv);

                float2 duv_dx = ddx(localUV);
                float2 duv_dy = ddy(localUV);
                half duv = (half)max(length(duv_dx), length(duv_dy));

                half moire = AntiMoireFactor(duv);

                float2 atlasUV = AtlasUV(localUV);

                half4 col = SampleAtlasUV(atlasUV);

                UNITY_BRANCH
                if (_CrtMixEnable > 0.5h)
                {
                    col.rgb = CrtPixelMix_AtlasUV(atlasUV, col.rgb, moire);
                }

                // Tint after the CRT mix: the mix is linear, so a post-multiply matches
                // tinting all three taps, and keeps its luma weight independent of the tint.
                col.rgb *= _Tint.rgb;

                // Phosphor
                UNITY_BRANCH
                if (_PhosphorEnable > 0.5h)
                {
                    col.rgb *= PhosphorMask(localUV, _PhosphorStrength * moire);
                }

                // Invert rect
                UNITY_BRANCH
                if (_InvertEnable > 0.5h)
                {
                    bool inRect = localUV.x >= _InvertRect.x && localUV.x <= _InvertRect.z &&
                                  localUV.y >= _InvertRect.y && localUV.y <= _InvertRect.w;
                    col.rgb = inRect ? 1.0h - col.rgb : col.rgb;
                }

                return half4(col.rgb, 1.0);
            }
            ENDCG
        }
    }

    Fallback "Unlit/Texture"
}

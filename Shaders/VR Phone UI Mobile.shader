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

Shader "OTT Labs/Unlit/VR Phone UI Pixel Mix Cyberpunk Glitch Mobile"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _Tint ("Tint (RGB)", Color) = (1,1,1,1)

        _ScanlineEnable ("Scanlines Enable", Float) = 1
        _ScanlineStrength ("Scanlines Strength", Range(0,1)) = 0.25
        _ScanlineDensity ("Scanlines Density", Range(50,1200)) = 320
        _ScanlineSpeed ("Scanlines Speed", Range(0,10)) = 1.2

        _VignetteEnable ("Vignette Enable", Float) = 1
        _VignetteStrength ("Vignette Strength", Range(0,1)) = 0.3
        _VignetteSoftness ("Vignette Softness", Range(0.01,1)) = 0.35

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
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma warning(default : 3206)
            #pragma multi_compile_instancing
            #pragma skip_variants DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED SHADOWS_SHADOWMASK
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4    _MainTex_ST;

            half4 _Tint;
            half  _ScanlineEnable;
            half  _ScanlineStrength;
            half  _ScanlineDensity;
            half  _ScanlineSpeed;
            half  _VignetteEnable;
            half  _VignetteStrength;
            half  _VignetteSoftness;
            half  _InvertEnable;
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
                half2 uv : TEXCOORD0;
                half2 atlasUV : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos     = UnityObjectToClipPos(v.vertex);
                o.uv      = (half2)v.uv;
                o.atlasUV = (half2)(v.uv * _MainTex_ST.xy + _MainTex_ST.zw);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half2 localUV = saturate(i.uv);

                half4 col = tex2D(_MainTex, i.atlasUV);
                col.rgb  *= _Tint.rgb;

                UNITY_BRANCH
                if (_ScanlineEnable > 0.5h)
                {
                    half t    = (half)frac(_Time.y);
                    half scan = abs(frac(localUV.y * _ScanlineDensity + t * _ScanlineSpeed) - 0.5h) * 2.0h;
                    col.rgb  *= lerp(1.0h, scan, _ScanlineStrength);
                }

                UNITY_BRANCH
                if (_VignetteEnable > 0.5h)
                {
                    half2 p  = localUV * 2.0h - 1.0h;
                    half  r2 = dot(p, p);
                    half  v  = 1.0h - smoothstep(1.0h - _VignetteSoftness, 1.0h, r2);
                    col.rgb *= lerp(1.0h, v, _VignetteStrength);
                }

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

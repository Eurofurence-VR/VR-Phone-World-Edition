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

// ============================================================================
//  OTT Labs - Noise Wireframe Hologram  (Baked Mask Wireframe - Mobile Variant)
//  VRChat-compatible (Built-in RP)
//
//  LOD 100 : Single-sample planar noise + baked wireframe mask texture
//            (Quest / mobile)
//            Assign Hologram_WireframeMask (baked via
//            OTT Labs > Generate Wireframe Mask From Selection).
//
//  Color correction (brightness / contrast / saturation / hue) is baked into
//  the Color Ramp texture at generation time via:
//    OTT Labs > Hologram Shader > Texture Size & Color Settings
//  Regenerate the ramp after changing those values.
//
//  For the PC-only version see  VR Phone Hologram Wireframe PC.shader
// ============================================================================
Shader "OTT Labs/Unlit/VR Phone Hologram Wireframe Mobile"
{
    Properties
    {
        // ─── Noise Texture  (OTT Labs > Hologram Shader > Generate Hologram Textures) ──────────
        _NoiseTex    ("Noise Texture (RGBA)",          2D)              = "white" {}
        _NoiseScaleR ("Noise UV Scale (R / XZ-plane)", Range(0.1, 10))  = 1.0
        _NoiseSpeedR ("Noise Scroll (R)",              Vector)          = ( 0.10,  0.05, 0, 0)

        // ─── Color Ramp  (CC baked in - regenerate via Texture Size & Color Settings)
        _ColorRamp   ("Color Ramp (L=dark, R=bright)", 2D)              = "white" {}

        // ─── Wireframe ────────────────────────────────────────────────────────
        // Bake the mask via:  OTT Labs > Generate Wireframe Mask From Selection
        _WireframeMaskTex ("Wireframe Mask Texture",  2D)              = "black" {}
        _WireframeMask    ("Wireframe Strength",       Range(0, 1))    = 0.90

        // ─── Emission ─────────────────────────────────────────────────────────
        _EmissionStrength ("Emission Strength", Range(0, 8)) = 2.0
    }

    // ========================================================================
    //  Quest / Mobile
    //  Single-sample planar noise (UV computed in vertex) + baked mask wireframe.
    //  Output matches combined LOD 100: col * w * emission (faces black, edges lit).
    // ========================================================================
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma warning(default : 3206)
            #pragma multi_compile_instancing
            #pragma multi_compile _ UNITY_SINGLE_PASS_STEREO STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma skip_variants DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED SHADOWS_SHADOWMASK
            #include "UnityCG.cginc"

            sampler2D _NoiseTex;
            sampler2D _ColorRamp;
            sampler2D _WireframeMaskTex;

            float  _NoiseScaleR;
            float4 _NoiseSpeedR;

            float  _WireframeMask;

            float  _EmissionStrength;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 clipPos : SV_POSITION;
                float2 noiseUV : TEXCOORD0;   // precomputed in vertex
                float2 uv      : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // ── Helpers ──────────────────────────────────────────────────────
            // VRChat injects _VRChatMirrorMode into all shaders; non-zero means
            // we are rendering into a mirror.  Freeze animation so the reflection
            // looks like a snapshot rather than an independently-animated live feed.
            uniform float _VRChatMirrorMode;
            inline bool IsInMirror() { return _VRChatMirrorMode != 0.0; }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp  = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.clipPos  = UnityObjectToClipPos(v.vertex);
                o.noiseUV  = wp.xz * _NoiseScaleR + _NoiseSpeedR.xy * (IsInMirror() ? 0.0 : _Time.y);
                o.uv       = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // ── Single noise fetch (UV precomputed in vertex) ────────────
                half3 col = tex2D(_ColorRamp, float2(tex2D(_NoiseTex, i.noiseUV).r, 0.5)).rgb;

                // ── Baked wireframe mask ─────────────────────────────────────
                half w = saturate(tex2D(_WireframeMaskTex, i.uv).r * _WireframeMask);

                return fixed4(col * w * _EmissionStrength, 1.0);
            }
            ENDCG
        }
    }

    FallBack "Unlit/Color"
}

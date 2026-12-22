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
//  OTT Labs - Noise Wireframe Hologram  (Barycentric Wireframe - PC Variant)
//  VRChat-compatible (Built-in RP)
//
//  LOD 300 : UV2 barycentric wireframe                     (PC / VR)
//            Requires UV2 baked with barycentric coords:
//              vertex 0 -> (1,0), vertex 1 -> (0,1), vertex 2 -> (0,0)
//            Use OTT Labs > Bake Barycentric UV2, or a custom import script.
//
//  Color correction (brightness / contrast / saturation / hue) is baked into
//  the Color Ramp texture at generation time via:
//    OTT Labs > Hologram Shader > Texture Size & Color Settings
//  Regenerate the ramp after changing those values.
//
//  For the mobile-only version see  VR Phone Hologram Wireframe Mobile.shader
// ============================================================================
Shader "OTT Labs/Unlit/VR Phone Hologram Wireframe PC"
{
    Properties
    {
        // ─── Noise Texture  (OTT Labs > Hologram Shader > Generate Hologram Textures) ──────────
        _NoiseTex    ("Noise Texture (RGBA)",          2D)              = "white" {}
        _NoiseScaleR ("Noise UV Scale (R / XZ-plane)", Range(0.1, 10))  = 1.0
        _NoiseScaleG ("Noise UV Scale (G / YZ-plane)", Range(0.1, 10))  = 1.5
        _NoiseScaleB ("Noise UV Scale (B / XY-plane)", Range(0.1, 10))  = 0.75
        _NoiseSpeedR ("Noise Scroll (R)",              Vector)          = ( 0.10,  0.05, 0, 0)
        _NoiseSpeedG ("Noise Scroll (G)",              Vector)          = ( 0.05,  0.10, 0, 0)
        _NoiseSpeedB ("Noise Scroll (B)",              Vector)          = (-0.07,  0.08, 0, 0)

        // ─── Color Ramp  (CC baked in - regenerate via Texture Size & Color Settings)
        _ColorRamp   ("Color Ramp (L=dark, R=bright)", 2D)              = "white" {}

        // ─── Wireframe ────────────────────────────────────────────────────────
        _WireframeWidth  ("Wireframe Width",    Range(0.0005, 0.05)) = 0.006
        _WireframeMask   ("Wireframe Strength", Range(0, 1))         = 0.90

        // ─── Emission ─────────────────────────────────────────────────────────
        _EmissionStrength ("Emission Strength", Range(0, 8)) = 2.0
    }

    // ========================================================================
    //  PC / VR
    //  Triplanar noise (UV computed in vertex) + UV2 barycentric wireframe.
    // ========================================================================
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        LOD 300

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

            float  _NoiseScaleR, _NoiseScaleG, _NoiseScaleB;
            float4 _NoiseSpeedR, _NoiseSpeedG, _NoiseSpeedB;

            float  _WireframeWidth;
            float  _WireframeMask;

            float  _EmissionStrength;

            // ── Structs ──────────────────────────────────────────────────────
            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 bary   : TEXCOORD1;   // UV2: baked bary xy; z = 1-x-y
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 clipPos     : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float2 bary        : TEXCOORD1;
                float2 noiseUV_R   : TEXCOORD2;   // precomputed in vertex
                float2 noiseUV_G   : TEXCOORD3;
                float2 noiseUV_B   : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // ── Helpers ──────────────────────────────────────────────────────
            // VRChat injects _VRChatMirrorMode into all shaders; non-zero means
            // we are rendering into a mirror.  Freeze animation so the reflection
            // looks like a snapshot rather than an independently-animated live feed.
            uniform float _VRChatMirrorMode;
            inline bool IsInMirror() { return _VRChatMirrorMode != 0.0; }

            // ── Vertex ───────────────────────────────────────────────────────
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float  t  = IsInMirror() ? 0.0 : _Time.y;

                // Scroll offsets wrapped to [0,1): _Time.y is unbounded, and once the offset
                // dominates the spatial term the whole UV inherits its float32 quantum.
                // Exact because _NoiseTex is Repeat-wrapped, and a per-draw uniform shift
                // leaves the derivatives (and so mip selection) untouched.
                float2 sR = frac(_NoiseSpeedR.xy * t);
                float2 sG = frac(_NoiseSpeedG.xy * t);
                float2 sB = frac(_NoiseSpeedB.xy * t);

                o.clipPos     = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.bary        = v.bary;
                o.noiseUV_R   = wp.yz * _NoiseScaleR + sR;
                o.noiseUV_G   = wp.xz * _NoiseScaleG + sG;
                o.noiseUV_B   = wp.xy * _NoiseScaleB + sB;
                return o;
            }

            // ── Fragment ─────────────────────────────────────────────────────
            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // ── Triplanar blend weights ─────────────────────────────────
                // normalize() omitted: scale cancels after /sum
                // pow(n,4) via squaring: muls instead of log/exp
                float3 blend = abs(i.worldNormal); blend *= blend; blend *= blend;
                blend /= blend.x + blend.y + blend.z + 1e-6;

                // ── Noise samples (UVs precomputed in vertex) ───────────────
                float4 nX = tex2D(_NoiseTex, i.noiseUV_R);
                float4 nY = tex2D(_NoiseTex, i.noiseUV_G);
                float4 nZ = tex2D(_NoiseTex, i.noiseUV_B);

                float3 noise = float3(
                    nX.r * blend.x + nY.r * blend.y + nZ.r * blend.z,
                    nX.g * blend.x + nY.g * blend.y + nZ.g * blend.z,
                    nX.b * blend.x + nY.b * blend.y + nZ.b * blend.z);

                // ── Color ramp (CC baked in) ────────────────────────────────
                float  luma = dot(noise, float3(0.2126, 0.7152, 0.0722));
                float3 col  = tex2D(_ColorRamp, float2(saturate(luma), 0.5)).rgb;

                // ── Barycentric wireframe (bary.z reconstructed from UV2 xy) ─
                float3 bary = float3(i.bary.x, i.bary.y, 1.0 - i.bary.x - i.bary.y);
                float3 d    = fwidth(bary);
                float3 aa   = smoothstep(float3(0,0,0), d, bary - d * _WireframeWidth * 200.0);
                float  w    = saturate((1.0 - min(min(aa.x, aa.y), aa.z)) * _WireframeMask);

                return fixed4(col * w * _EmissionStrength, 1.0);
            }
            ENDCG
        }
    }

    FallBack "Unlit/Color"
}

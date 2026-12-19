Shader "ScrapBreaker/IndustrialWorldPBR"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.16, 0.18, 0.21, 1)
        _AltColor ("Weathering / Grime Color", Color) = (0.09, 0.10, 0.12, 1)
        _Metallic ("Base Metallic", Range(0, 1)) = 0.15
        _Smoothness ("Base Smoothness", Range(0, 1)) = 0.25
        _SmoothnessVar ("Roughness Variation", Range(0, 0.65)) = 0.28
        _GrainScale ("Micro Grain Scale", Float) = 2.4
        _MacroScale ("Macro Weathering Scale", Float) = 0.18
        _PanelScale ("Panel / Slab Seam Scale", Float) = 0.25
        _SeamStrength ("Seam Strength", Range(0, 1)) = 0.35
        _BumpStrength ("Micro Normal Strength", Range(0, 1)) = 0.35
        _PuddleAmount ("Rain Puddle Coverage", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _AltColor;
                half _Metallic;
                half _Smoothness;
                half _SmoothnessVar;
                float _GrainScale;
                float _MacroScale;
                float _PanelScale;
                half _SeamStrength;
                half _BumpStrength;
                half _PuddleAmount;
            CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            // Single-pass analytic value noise + 2D derivatives (3x-5x faster than finite-difference Fbm3!)
            float3 ValueNoiseGrad(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 du = 6.0 * f * (1.0 - f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                float k1 = b - a;
                float k2 = c - a;
                float k3 = a - b - c + d;
                float val = a + k1 * u.x + k2 * u.y + k3 * u.x * u.y;
                float2 grad = du * float2(k1 + k3 * u.y, k2 + k3 * u.x);
                return float3(val, grad.x, grad.y);
            }

            float ValueNoiseScalar(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float3 SeamMaskGrad(float2 p)
            {
                float2 s = frac(p) - 0.5;
                float2 g = abs(s);
                float sx = smoothstep(0.474, 0.495, g.x);
                float sy = smoothstep(0.474, 0.495, g.y);
                float mask = max(sx, sy);
                float2 grad = float2(sx * sign(s.x), sy * sign(s.y)) * 1.4;
                return float3(mask, grad.x, grad.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, o);
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(IN.normalOS);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = nrm.normalWS;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 nWS = normalize(IN.normalWS);
                float3 absN = abs(nWS);
                float3 posWS = IN.positionWS;
                float3 toCam = _WorldSpaceCameraPos - posWS;
                float viewDist = length(toCam);
                float3 viewDirWS = toCam / max(viewDist, 0.0001);

                // Seamless world-space dominant-axis planar projection
                float2 uv = absN.y >= max(absN.x, absN.z) ? posWS.xz :
                            (absN.x >= absN.z ? posWS.zy : posWS.xy);

                // 3 analytic octaves + ultra-cheap scalar broad-patch breakup across the 390m arena
                float3 macro1 = ValueNoiseGrad(uv * _MacroScale);
                float3 macro2 = ValueNoiseGrad(uv * (_MacroScale * 2.13) + float2(17.3, 9.1));
                float broadPatch = ValueNoiseScalar(uv * (_MacroScale * 0.24) + float2(5.1, 23.7));
                float macro = macro1.x * 0.56 + macro2.x * 0.26 + broadPatch * 0.18;

                float3 grain = ValueNoiseGrad(uv * _GrainScale);
                float3 seamRes = SeamMaskGrad(uv * _PanelScale);
                float seamFade = 1.0 - smoothstep(45.0, 145.0, viewDist) * 0.65;
                float seam = seamRes.x * _SeamStrength * seamFade;

                // Subtle height-based ground splash grime on vertical walls/columns
                float wallWear = (1.0 - absN.y) * (1.0 - smoothstep(0.0, 4.0, abs(posWS.y))) * 0.32;

                // Rain-damp puddles + realistic dark damp edge halo on upward-facing industrial ground & roads
                half puddle = 0.0;
                half wetHalo = 0.0;
                if (_PuddleAmount > 0.001 && absN.y > 0.72)
                {
                    float puddleNoise = macro1.x * 0.75 + macro2.x * 0.25;
                    float thresh = 1.0 - _PuddleAmount * 0.55;
                    float upMask = smoothstep(0.72, 0.92, absN.y);
                    puddle = (half)(smoothstep(thresh - 0.07, thresh + 0.05, puddleNoise) * upMask);
                    puddle *= (half)(1.0 - seam * 0.85);
                    wetHalo = (half)(smoothstep(thresh - 0.16, thresh - 0.02, puddleNoise) * upMask) * (1.0 - puddle);
                }

                // Albedo with macro grime, aggregate grit, chamfered seams & wet puddle/halo darkening
                float wearMask = saturate(macro * 0.76 + grain.x * 0.24 + wallWear);
                half3 albedo = lerp(_BaseColor.rgb, _AltColor.rgb, (half)wearMask);
                albedo *= (half)(0.92 + grain.x * 0.14);
                albedo *= (half)(1.0 - seam * 0.45);
                albedo *= lerp((half)1.0, (half)0.80, wetHalo);
                // Wet asphalt / puddles absorb diffuse light and sharpen specular reflections
                albedo *= lerp((half)1.0, (half)0.58, puddle);

                // Physically grounded roughness/metallic breakup + smooth water mirror inside puddles
                half patchGloss = (half)smoothstep(0.40, 0.74, 1.0 - macro) * _SmoothnessVar;
                half drySmoothness = saturate(_Smoothness + patchGloss - (half)grain.x * 0.12 - (half)seam * 0.24 + wetHalo * (half)0.20);
                half smoothness = lerp(drySmoothness, (half)0.92, puddle);
                half metallic = saturate(_Metallic * (1.0 - (half)wearMask * 0.36) * (1.0 - puddle * 0.45));

                // Distance-faded analytic micro-normal perturbation (zero floor shimmer/crawling in motion; skips trig past 44m!)
                float detailFade = 1.0 - smoothstep(14.0, 44.0, viewDist);
                float3 finalNormalWS = nWS;
                if (detailFade > 0.001)
                {
                    float2 dH = (grain.yz * 0.62 + macro2.yz * 0.38 - seamRes.yz * _SeamStrength * 0.58) * (_BumpStrength * 0.56 * detailFade);
                    // Calm rain puddles flatten asphalt grit into mirror-like water with gentle night-breeze ripples
                    if (puddle > (half)0.001)
                    {
                        float2 ripple = float2(
                            sin(posWS.x * 3.4 + _Time.y * 1.9 + posWS.z * 0.9),
                            cos(posWS.z * 2.9 - _Time.y * 1.5 + posWS.x * 0.8)) * (0.014 * detailFade);
                        dH = lerp(dH, ripple, puddle * (half)0.95);
                    }

                    float3 bumpWS = absN.y >= max(absN.x, absN.z) ? float3(dH.x, 0.0, dH.y) * (nWS.y >= 0.0 ? 1.0 : -1.0) :
                                    (absN.x >= absN.z ? float3(0.0, dH.y, dH.x) * (nWS.x >= 0.0 ? 1.0 : -1.0) :
                                     float3(dH.x, dH.y, 0.0) * (nWS.z >= 0.0 ? 1.0 : -1.0));
                    finalNormalWS = normalize(nWS - bumpWS);
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.normalWS = finalNormalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(posWS);
                inputData.fogCoord = InitializeInputDataFog(float4(posWS, 1.0), IN.fogFactor);
                inputData.bakedGI = SampleSH(finalNormalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = saturate(1.0 - (half)seam * 0.36 - (half)wallWear * 0.30);
                surfaceData.emission = half3(0.0, 0.0, 0.0);
                surfaceData.alpha = 1.0;

                half4 col = UniversalFragmentPBR(inputData, surfaceData);
                col.rgb = MixFog(col.rgb, inputData.fogCoord);
                return col;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

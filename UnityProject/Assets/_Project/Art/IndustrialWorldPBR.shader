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
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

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
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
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

            float Fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * ValueNoise(p); p = p * 2.03 + 17.3; a *= 0.5;
                v += a * ValueNoise(p); p = p * 2.05 + 31.7; a *= 0.5;
                v += a * ValueNoise(p);
                return v;
            }

            float SeamMask(float2 p)
            {
                float2 g = abs(frac(p) - 0.5);
                float edge = max(g.x, g.y);
                return smoothstep(0.478, 0.496, edge);
            }

            Varyings vert(Attributes IN)
            {
                Varyings o;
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
                float3 nWS = normalize(IN.normalWS);
                float3 absN = abs(nWS);
                float3 posWS = IN.positionWS;

                // Seamless world-space dominant-axis planar projection (zero UV stretching on any cube or ramp!)
                float2 uv = absN.y >= max(absN.x, absN.z) ? posWS.xz :
                            (absN.x >= absN.z ? posWS.zy : posWS.xy);

                float macro = Fbm3(uv * _MacroScale);
                float grain = Fbm3(uv * _GrainScale);
                float fine = ValueNoise(uv * (_GrainScale * 4.5));
                float seam = SeamMask(uv * _PanelScale) * _SeamStrength;

                // Subtle height-based ground grime on vertical walls/pillars
                float wallWear = (1.0 - absN.y) * saturate(1.0 - abs(posWS.y) * 0.25) * 0.28;

                // Albedo with macro weathering, micro surface grit, and panel seams
                float wearMask = saturate(macro * 0.72 + grain * 0.28 + wallWear);
                half3 albedo = lerp(_BaseColor.rgb, _AltColor.rgb, wearMask);
                albedo *= (0.86 + fine * 0.22);
                albedo *= (1.0 - seam * 0.42);

                // Physically grounded roughness/metallic breakup (eliminates uniform plastic specular!)
                // Damp/worn patches catch subtle grazing moonlight while rusted/dusty patches stay matte.
                half patchGloss = smoothstep(0.42, 0.74, 1.0 - macro) * _SmoothnessVar;
                half smoothness = saturate(_Smoothness + patchGloss - grain * 0.14 - seam * 0.25);
                half metallic = saturate(_Metallic * (1.0 - wearMask * 0.45));

                // Derivative-free analytic world-space normal perturbation from micro-grain + seams
                float eps = 0.06;
                float hC = grain * 0.65 + fine * 0.35 - seam * 0.55;
                float hX = Fbm3((uv + float2(eps, 0.0)) * _GrainScale) * 0.65 + ValueNoise((uv + float2(eps, 0.0)) * (_GrainScale * 4.5)) * 0.35 - SeamMask((uv + float2(eps, 0.0)) * _PanelScale) * _SeamStrength * 0.55;
                float hY = Fbm3((uv + float2(0.0, eps)) * _GrainScale) * 0.65 + ValueNoise((uv + float2(0.0, eps)) * (_GrainScale * 4.5)) * 0.35 - SeamMask((uv + float2(0.0, eps)) * _PanelScale) * _SeamStrength * 0.55;
                float2 dH = float2(hC - hX, hC - hY) * (_BumpStrength * 2.2);

                float3 bumpWS = absN.y >= max(absN.x, absN.z) ? float3(dH.x, 0.0, dH.y) :
                                (absN.x >= absN.z ? float3(0.0, dH.y, dH.x) : float3(dH.x, dH.y, 0.0));
                float3 finalNormalWS = normalize(nWS + bumpWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.normalWS = finalNormalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(posWS);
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
                surfaceData.occlusion = saturate(1.0 - seam * 0.35 - wallWear * 0.3);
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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

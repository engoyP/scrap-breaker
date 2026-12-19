Shader "ScrapBreaker/IndustrialPropPBR"
{
    Properties
    {
        [MainTexture] _BaseMap ("Palette Albedo", 2D) = "white" {}
        _MetallicGlossMap ("Palette Metallic (R) Smoothness (A)", 2D) = "black" {}
        _EmissionMap ("Palette Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (1.15, 1.15, 1.15, 1)
        _Smoothness ("Smoothness Scale", Range(0, 1)) = 0.72
        _WearStrength ("Weathering & Grime Strength", Range(0, 0.6)) = 0.26
        _GrainScale ("Surface Micro Grain Scale", Float) = 6.5
        _BumpStrength ("Micro Normal Strength", Range(0, 0.6)) = 0.22
        _RimStrength ("Moonlight Fresnel Rim", Range(0, 0.6)) = 0.20
        _RimColor ("Moonlight Rim Tint", Color) = (0.34, 0.56, 0.74, 1)
        _InstanceTintVar ("Per-Prop Weathering Variation", Range(0, 0.25)) = 0.11
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _EmissionColor;
                half _Smoothness;
                half _WearStrength;
                float _GrainScale;
                half _BumpStrength;
                half _RimStrength;
                half4 _RimColor;
                half _InstanceTintVar;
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_EmissionMap);      SAMPLER(sampler_EmissionMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float3 normalOS : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                half objSeed : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            // Single-pass analytic value noise + 2D derivatives (only 4 hashes total!)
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
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                o.positionOS = IN.positionOS.xyz;
                o.normalOS = IN.normalOS;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);

                // Smooth continuous spatial weathering seed (identical across SRP Batcher MeshRenderer & UNITY_INSTANCING_ENABLED DrawMeshInstanced; disabled on moving tools/vehicles via _InstanceTintVar = 0)
                float3 objOriginWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float2 anchor = float2(objOriginWS.x, objOriginWS.z) * 0.42 + float2(objOriginWS.y * 0.37, -objOriginWS.y * 0.29);
                o.objSeed = _InstanceTintVar > 0.0001 ? (half)ValueNoiseScalar(anchor) : (half)0.5;
                return o;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(IN.positionCS);
                #endif

                half3 baseAlbedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                half4 metalGloss = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, IN.uv);
                half3 emissionTex = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, IN.uv).rgb;
                half3 emission = emissionTex * _EmissionColor.rgb;
                half emLum = max(emissionTex.r, max(emissionTex.g, emissionTex.b));

                float3 nWS = normalize(IN.normalWS);
                float3 nOS = normalize(IN.normalOS);
                float3 absNOS = abs(nOS);
                float3 posWS = IN.positionWS;
                float3 toCam = _WorldSpaceCameraPos - posWS;
                float viewDist = length(toCam);
                float3 viewDirWS = toCam / max(viewDist, 0.0001);

                // Dominant-axis object-space projection (both positionOS & normalOS in exact same space: zero distortion on rotated props/tools!)
                float3 pSample = IN.positionOS;
                float2 pUV = absNOS.y >= max(absNOS.x, absNOS.z) ? pSample.xz :
                             (absNOS.x >= absNOS.z ? pSample.zy : pSample.xy);

                half baseMetal = metalGloss.r;
                half baseSmooth = metalGloss.a * _Smoothness;

                // Brushed anisotropic stretch on metals, isotropic grain on matte wood/rubber/paint
                float2 grainUV = lerp(pUV * _GrainScale, float2(pUV.x * _GrainScale * 2.2, pUV.y * _GrainScale * 0.55), baseMetal);
                float3 g1 = ValueNoiseGrad(grainUV);
                float3 macro = ValueNoiseGrad(pUV * 1.45 + float2(0.73, 1.31));

                // Subtle bottom-contact grounding grime, upward dust & cold-night rain-dew dampness
                half contactAO = lerp((half)0.76, (half)1.0, (half)smoothstep(-0.08, 0.38, IN.positionOS.y));
                half topFacing = saturate(nWS.y);
                half topDust = saturate(nWS.y * 0.65 + 0.15) * (half)(macro.x * 0.18);
                half topDew = smoothstep((half)0.58, (half)0.94, topFacing) * (half)(0.42 + macro.x * 0.58) * ((half)1.0 - saturate(emLum * 2.0));
                half grimeMask = saturate((half)macro.x * 0.65 + (half)(1.0 - g1.x) * 0.35 + (1.0 - contactAO) * 0.55);
                grimeMask *= (1.0 - saturate(emLum * 2.0));

                // Per-prop organic value/warmth variation so clustered crates/drums/cars never look copy-pasted
                half varSigned = (IN.objSeed - (half)0.5) * 2.0;
                half3 tintVar = half3(1.0 + varSigned * _InstanceTintVar * 0.75,
                                      1.0 + varSigned * _InstanceTintVar * 0.45,
                                      1.0 - varSigned * _InstanceTintVar * 0.35);

                // Industrial rust/soot darkening in crevices + scratched edge metallic sheen
                half3 grimeColor = lerp(half3(0.065, 0.075, 0.092), half3(0.155, 0.09, 0.06), baseMetal);
                half3 albedo = baseAlbedo * tintVar;
                albedo = lerp(albedo, grimeColor, grimeMask * _WearStrength);
                albedo *= (0.93 + (half)g1.x * 0.13);
                albedo = lerp(albedo, albedo + half3(0.035, 0.042, 0.052), topDust * 0.55);
                albedo *= lerp((half)1.0, (half)0.89, topDew * (half)0.55);

                // Physically grounded roughness breakup + night-dew top sheen so scrap mountains glint in moonlight & weapon flashes!
                half smoothBreakup = ((half)macro.x - (half)0.48) * 0.24 - (half)g1.x * 0.08;
                half smoothness = saturate(baseSmooth + smoothBreakup - grimeMask * 0.16 + topDew * (half)0.17);
                half metallic = saturate(baseMetal * (1.0 - grimeMask * 0.28));

                // Distance-faded analytic object-space micro-normal transformed cleanly to world space (zero shimmer past 26m; skips per-pixel inverse matrix multiply for far-field props!)
                float detailFade = 1.0 - smoothstep(10.0, 26.0, viewDist);
                float3 finalNormalWS = nWS;
                if (detailFade > 0.001)
                {
                    float2 dH = (g1.yz * 0.65 + macro.yz * 0.35) * (_BumpStrength * detailFade);
                    float3 bumpOS = absNOS.y >= max(absNOS.x, absNOS.z) ? float3(dH.x, 0.0, dH.y) * (nOS.y >= 0.0 ? 1.0 : -1.0) :
                                    (absNOS.x >= absNOS.z ? float3(0.0, dH.y, dH.x) * (nOS.x >= 0.0 ? 1.0 : -1.0) :
                                     float3(dH.x, dH.y, 0.0) * (nOS.z >= 0.0 ? 1.0 : -1.0));
                    finalNormalWS = normalize(TransformObjectToWorldNormal(normalize(nOS - bumpOS)));
                }

                // Crisp cold-moonlight Fresnel edge rim for dramatic multi-tier silhouette separation across the 390m yard
                half ndotv = saturate((half)dot(finalNormalWS, viewDirWS));
                half fresnel = pow(max((half)1.0 - ndotv, (half)0.0001), (half)2.85);
                half distRim = (half)(1.0 + smoothstep(36.0, 180.0, viewDist) * 0.22);
                half rimMask = fresnel * _RimStrength * distRim * ((half)0.42 + baseMetal * (half)0.58) * ((half)0.40 + saturate((half)finalNormalWS.y) * (half)0.60);
                half3 rimEmission = _RimColor.rgb * rimMask * ((half)1.0 - saturate(emLum));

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
                surfaceData.occlusion = contactAO * saturate(1.0 - grimeMask * 0.20);
                surfaceData.emission = emission + rimEmission;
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

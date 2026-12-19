Shader "ScrapBreaker/VolumetricLightCone"
{
    Properties
    {
        _Color ("Cone Color", Color) = (0.95, 0.72, 0.42, 0.14)
        _Softness ("Edge Softness", Range(0.5, 4.0)) = 1.85
        _VerticalPower ("Vertical Falloff", Range(0.5, 4.0)) = 1.65
        _NearFade ("Camera Near Fade", Range(0.5, 12.0)) = 3.5
        _FarFadeStart ("Far Fade Start", Range(40.0, 260.0)) = 110.0
        _FarFadeEnd ("Far Fade End", Range(120.0, 480.0)) = 260.0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "VolumetricCone"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Softness;
                half _VerticalPower;
                half _NearFade;
                half _FarFadeStart;
                half _FarFadeEnd;
            CBUFFER_END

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
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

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
                o.uv = IN.uv;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 nWS = normalize(IN.normalWS);
                float3 toCam = _WorldSpaceCameraPos - IN.positionWS;
                float dist = length(toCam);
                float3 viewDir = toCam / max(dist, 0.0001);

                // Smooth Fresnel silhouette feathering so cone edges are never sharp polygons
                half edge = pow(max(saturate((half)abs(dot(nWS, viewDir))), (half)0.0001), _Softness);
                // UV.y = 1 at lamp source, 0 at ground; soft feather near both ends
                half vFade = pow(max(saturate((half)IN.uv.y), (half)0.0001), _VerticalPower) * smoothstep(0.0, 0.18, IN.uv.y) * (1.0 - smoothstep(0.88, 1.0, IN.uv.y));
                // Gentle drifting cold-night mist variation so light shafts softly breathe
                half mist = (half)(0.84 + 0.16 * sin(IN.positionWS.y * 0.72 - _Time.y * 0.55 + IN.positionWS.x * 0.28) *
                                                 cos(IN.positionWS.z * 0.34 + _Time.y * 0.35));
                // Avoid harsh clipping when player walks right through a light cone
                half camFade = (half)smoothstep(0.6, (float)_NearFade, dist);
                // Distant atmospheric attenuation across the 390m vista (defaults 110m -> 260m)
                half farFade = (half)(1.0 - smoothstep((float)_FarFadeStart, max((float)_FarFadeEnd, (float)_FarFadeStart + 1.0), dist));

                half alpha = _Color.a * edge * vFade * mist * camFade * farFade;
                return half4(_Color.rgb * alpha, 0.0);
            }
            ENDHLSL
        }
    }
}

Shader "ScrapBreaker/WeaponGlowParticle"
{
    Properties
    {
        _CorePower ("Core Sharpness", Range(1.5, 8.0)) = 3.8
        _CoreWhite ("White-Hot Core Blend", Range(0.0, 1.0)) = 0.55
        _GlowBoost ("HDR Glow Multiplier", Range(0.5, 4.0)) = 1.65
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+12" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "WeaponParticle"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _CorePower;
                half _CoreWhite;
                half _GlowBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes IN)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                o.uv = IN.uv;
                o.color = IN.color;
                return o;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Procedural smooth radial optical orb / stretched incandescent spark needle (zero square quad edges!)
                float2 d = (IN.uv - 0.5) * 2.0;
                half dist = (half)length(d);
                half radial = saturate((half)1.0 - dist);
                half halo = radial * radial;
                half core = pow(max(radial, (half)0.0001), _CorePower);

                half peak = max(IN.color.r, max(IN.color.g, IN.color.b));
                half3 hotCore = half3(peak, peak, peak) * (half)1.2;
                half3 col = lerp(IN.color.rgb, max(IN.color.rgb, hotCore), core * _CoreWhite);
                half energy = (halo * (half)0.58 + core * (half)1.35) * _GlowBoost * IN.color.a;
                return half4(col * energy, (half)0.0);
            }
            ENDHLSL
        }
    }
}

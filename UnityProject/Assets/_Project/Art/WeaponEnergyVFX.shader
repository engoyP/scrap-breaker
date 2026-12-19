Shader "ScrapBreaker/WeaponEnergyVFX"
{
    Properties
    {
        _CorePower ("Core Tightness", Range(1.0, 10.0)) = 4.2
        _ScrollSpeed ("Pulse Flow Speed", Float) = 7.5
        _PulseFreq ("Pulse Frequency", Float) = 3.5
        _PulseAmp ("Pulse Modulation", Range(0.0, 0.75)) = 0.26
        _CoreWhite ("White-Hot Core Blend", Range(0.0, 1.0)) = 0.58
        _EdgeFade ("End Tip Fade", Range(0.0, 0.35)) = 0.06
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "WeaponEnergy"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _CorePower;
                float _ScrollSpeed;
                float _PulseFreq;
                half _PulseAmp;
                half _CoreWhite;
                half _EdgeFade;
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
                // Cross-section radial profile: incandescent core + soft colored energy sheath
                half v = abs(IN.uv.y - (half)0.5) * (half)2.0;
                half invV = max(saturate((half)1.0 - v), (half)0.0001);
                half halo = pow(invV, (half)1.65);
                half core = pow(invV, _CorePower);

                // Dual-harmonic scrolling energy surge along beam length
                float phase1 = IN.uv.x * _PulseFreq * 6.2831853 - _Time.y * _ScrollSpeed;
                float phase2 = IN.uv.x * _PulseFreq * 11.7 - _Time.y * (_ScrollSpeed * 1.55);
                half surge = (half)(1.0 - _PulseAmp) + _PulseAmp * (half)(0.5 + 0.5 * sin(phase1));
                half ripple = (half)(0.86 + 0.14 * cos(phase2));

                // Smooth tip feathering (set _EdgeFade = 0 on closed shockwave rings for seamless loops)
                half tip = (half)1.0;
                if (_EdgeFade > (half)0.001)
                {
                    tip = smoothstep((half)0.0, _EdgeFade, (half)IN.uv.x) *
                          ((half)1.0 - smoothstep((half)1.0 - _EdgeFade, (half)1.0, (half)IN.uv.x));
                }

                half peak = max(IN.color.r, max(IN.color.g, IN.color.b));
                half3 hotWhite = half3(peak, peak, peak) * (half)1.15;
                half3 col = lerp(IN.color.rgb, max(IN.color.rgb, hotWhite), core * _CoreWhite);
                half intensity = (halo * (half)0.62 + core * (half)1.42) * surge * ripple * tip * IN.color.a;
                return half4(col * intensity, (half)0.0);
            }
            ENDHLSL
        }
    }
}

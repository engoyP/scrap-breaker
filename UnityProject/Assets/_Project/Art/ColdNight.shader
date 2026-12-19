Shader "ScrapBreaker/ColdNight"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.025, 0.042, 0.075, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.065, 0.098, 0.155, 1)
        _HorizonColor ("Horizon Haze", Color) = (0.145, 0.165, 0.195, 1)
        _IndustrialGlow ("Industrial Horizon Warmth", Color) = (0.24, 0.17, 0.12, 1)
        _MoonDir ("Moon Direction", Vector) = (-0.42, 0.67, 0.61, 0)
        _MoonColor ("Moon Color", Color) = (0.85, 0.91, 1.0, 1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _IndustrialGlow;
                float4 _MoonDir;
                half4 _MoonColor;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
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

            float FbmClouds(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    v += a * Noise2D(p);
                    p = p * 2.07 + float2(13.7, 7.3);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                o.dirWS = IN.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 d = normalize(IN.dirWS);
                float y = d.y;
                float up = saturate(y);

                // Multi-band twilight industrial sky gradient
                float3 sky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, pow(up, 0.42));
                sky = lerp(sky, _ZenithColor.rgb, pow(up, 1.35));

                // Subtle distant industrial sodium haze along the low horizon band
                float horizonBand = exp(-abs(y) * 9.5);
                float cityAzimuth = 0.45 + 0.55 * saturate(sin(atan2(d.x, d.z) * 2.0 + 0.6));
                sky += _IndustrialGlow.rgb * horizonBand * cityAzimuth * 0.42;

                // Below horizon ground bounce darkening
                if (y < 0.0)
                {
                    sky = lerp(sky, _ZenithColor.rgb * 0.55, saturate(-y * 4.5));
                }

                // Moon disc + soft atmospheric Mie scattering halo
                float3 moonDir = normalize(_MoonDir.xyz);
                float moonDot = saturate(dot(d, moonDir));
                float moonHalo = pow(moonDot, 12.0) * 0.14 + pow(moonDot, 96.0) * 0.28;
                float moonDisc = smoothstep(0.9986, 0.9994, moonDot) * 1.4;
                sky += _MoonColor.rgb * (moonHalo + moonDisc) * smoothstep(-0.05, 0.08, y);

                // Layered moonlit industrial cloud deck (upper hemisphere only)
                if (y > 0.02)
                {
                    float2 cloudUV = d.xz / (y + 0.16) * 0.55;
                    float n = FbmClouds(cloudUV);
                    float cloudMask = smoothstep(0.46, 0.78, n) * smoothstep(0.02, 0.22, y) * (1.0 - smoothstep(0.65, 0.98, y) * 0.35);
                    float3 cloudLit = lerp(_MidSkyColor.rgb * 0.65, _MoonColor.rgb * 0.32, pow(moonDot, 3.0) * 0.65 + 0.25);
                    sky = lerp(sky, cloudLit, cloudMask * 0.55);

                    // Crisp faint stars peeking through clear zenith patches
                    float2 starGrid = floor(d.xz / (y + 0.35) * 160.0);
                    float s = Hash21(starGrid);
                    float star = step(0.9965, s) * (1.0 - cloudMask) * smoothstep(0.18, 0.55, y);
                    sky += _MoonColor.rgb * star * 0.38;
                }

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}

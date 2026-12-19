Shader "ScrapBreaker/ColdNight"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.018, 0.034, 0.064, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.055, 0.088, 0.145, 1)
        _HorizonColor ("Horizon Haze", Color) = (0.135, 0.158, 0.192, 1)
        _IndustrialGlow ("Industrial Horizon Warmth", Color) = (0.28, 0.18, 0.11, 1)
        _MoonDir ("Moon Direction", Vector) = (-0.42, 0.67, 0.61, 0)
        _MoonColor ("Moon Color", Color) = (0.86, 0.92, 1.0, 1)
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

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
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
                v += a * Noise2D(p); p = p * 2.04 + float2(13.7, 7.3); a *= 0.5;
                v += a * Noise2D(p); p = p * 2.08 + float2(29.1, 17.5); a *= 0.5;
                v += a * Noise2D(p); p = p * 2.03 + float2(5.9, 41.2); a *= 0.5;
                v += a * Noise2D(p);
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
                float up = max(saturate(y), 0.0001);

                // Multi-band cold industrial night gradient
                float3 sky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, pow(up, 0.40));
                sky = lerp(sky, _ZenithColor.rgb, pow(up, 1.32));

                // Azimuthal warm industrial horizon light pollution (smelters & distant docks)
                float az = atan2(d.x, d.z);
                float horizonBand = exp(-abs(y) * 9.0);
                float cityAzimuth = 0.38 + 0.62 * saturate(sin(az * 2.0 + 0.65) * 0.65 + cos(az * 3.0 - 1.1) * 0.35 + 0.35);
                sky += _IndustrialGlow.rgb * horizonBand * cityAzimuth * 0.50;

                // Below horizon ground bounce darkening
                if (y < 0.0)
                {
                    sky = lerp(sky, _ZenithColor.rgb * 0.45, saturate(-y * 4.5));
                }

                // Moon disc + dual-lobe Mie atmospheric scattering halo
                float3 moonDir = normalize(_MoonDir.xyz);
                float moonDot = max(saturate(dot(d, moonDir)), 0.0001);
                float moonHalo = pow(moonDot, 8.0) * 0.11 + pow(moonDot, 48.0) * 0.22 + pow(moonDot, 220.0) * 0.35;
                float moonDisc = smoothstep(0.9987, 0.99945, moonDot) * 1.65;
                sky += _MoonColor.rgb * (moonHalo + moonDisc) * smoothstep(-0.04, 0.08, y);

                // Slowly drifting 2-layer moonlit industrial cloud deck
                if (y > 0.015)
                {
                    float t = _Time.y;
                    float2 cloudUV = d.xz / (y + 0.17) * 0.52 + float2(t * 0.0042, t * 0.0016);
                    float n = FbmClouds(cloudUV);
                    float detail = Noise2D(cloudUV * 3.4 - float2(t * 0.006, 0.0));
                    float cloudDensity = saturate((n * 0.80 + detail * 0.20 - 0.44) * 2.6);
                    float horizonFade = smoothstep(0.015, 0.22, y) * (1.0 - smoothstep(0.68, 0.99, y) * 0.35);
                    float cloudMask = cloudDensity * horizonFade;

                    // Silver lining near moon, warm under-lit haze near horizon, dark cloud bellies overhead
                    float silver = pow(moonDot, 4.0) * 0.72 + pow(moonDot, 24.0) * 0.55;
                    float3 cloudDark = _ZenithColor.rgb * 0.85 + _IndustrialGlow.rgb * exp(-y * 5.0) * 0.24;
                    float3 cloudLit = _MoonColor.rgb * (0.28 + silver * 0.45);
                    float3 cloudCol = lerp(cloudDark, cloudLit, saturate(silver * 0.75 + (1.0 - cloudDensity) * 0.38));
                    sky = lerp(sky, cloudCol, cloudMask * 0.66);

                    // Crisp faint stars peeking through clear zenith patches with gentle atmospheric twinkle
                    float2 starPos = d.xz / (y + 0.35) * 175.0;
                    float2 starCell = floor(starPos);
                    float s = Hash21(starCell);
                    if (s > 0.9958)
                    {
                        float2 local = frac(starPos) - 0.5;
                        float dotStar = 1.0 - smoothstep(0.05, 0.35, length(local));
                        float twinkle = 0.72 + 0.28 * sin(t * (1.8 + frac(s * 97.0) * 3.2) + s * 628.0);
                        float starMask = dotStar * twinkle * (1.0 - cloudMask * 0.92) * smoothstep(0.16, 0.52, y);
                        sky += _MoonColor.rgb * starMask * 0.52;
                    }
                }

                // Distant industrial skyline silhouette band (factory roofs, gantry frames & smokestacks along 390m vista horizon)
                if (y > -0.02 && y < 0.095)
                {
                    float u = (az + 3.14159265) * 9.5;
                    float cell = floor(u);
                    float f = frac(u);
                    float hBlock = 0.014 + Hash11(cell * 1.37) * 0.032;
                    float blockEdge = smoothstep(0.08, 0.115, f) * (1.0 - smoothstep(0.895, 0.93, f));
                    // Occasional tall smokestack / crane mast silhouette
                    float hasTower = step(0.76, Hash11(cell * 5.13 + 3.1));
                    float towerEdge = smoothstep(0.41, 0.435, f) * (1.0 - smoothstep(0.545, 0.57, f));
                    float towerMask = hasTower * towerEdge;
                    float towerH = 0.042 + Hash11(cell * 9.2) * 0.036;
                    float skylineH = max(hBlock * blockEdge, towerMask * towerH);
                    float sil = 1.0 - smoothstep(skylineH - 0.0025, skylineH + 0.0025, y);
                    float3 silColor = lerp(_ZenithColor.rgb * 0.55, _HorizonColor.rgb * 0.42, saturate(y * 10.0));
                    sky = lerp(sky, silColor, sil * 0.72);

                    // Subtle distant tower aviation beacon pinpoint on tall stacks
                    if (hasTower > 0.5 && y > towerH - 0.006 && y < towerH + 0.004)
                    {
                        float dx = (f - 0.49) * 18.0;
                        float dy = (y - (towerH - 0.0015)) * 220.0;
                        float beacon = exp(-(dx * dx + dy * dy) * 3.5);
                        float pulse = 0.55 + 0.45 * sin(_Time.y * 2.1 + cell * 2.7);
                        sky += _IndustrialGlow.rgb * (beacon * pulse * 0.85);
                    }
                }

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}

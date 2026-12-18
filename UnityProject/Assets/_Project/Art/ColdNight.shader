Shader "ScrapBreaker/ColdNight"
{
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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Sky { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            Sky vert(float4 position : POSITION)
            {
                Sky o;
                o.position = TransformObjectToHClip(position.xyz);
                o.direction = position.xyz;
                return o;
            }
            half4 frag(Sky input) : SV_Target
            {
                float y = normalize(input.direction).y;
                float3 pole = y > 0 ? float3(7,12,24) : float3(11,16,27);
                float3 sky = lerp(float3(19,32,58), pole, sqrt(abs(y))) / 255;
                #ifndef UNITY_COLORSPACE_GAMMA
                sky = SRGBToLinear(sky);
                #endif
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}

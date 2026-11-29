Shader "ConductorChaos/WeatherParticles"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Shape ("Shape: rain, ring, bolt", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Shape;
            CBUFFER_END

            struct Input { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Output Vert(Input input)
            {
                Output output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color * _Tint;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Output input) : SV_Target
            {
                half mask = 1.0;
                if (_Shape < .5)
                {
                    float2 edge = min(input.uv, 1.0 - input.uv);
                    mask = smoothstep(0,.19,edge.x) * smoothstep(0,.18,edge.y);
                }
                else if (_Shape < 1.5)
                {
                    float radius = length(input.uv - .5) * 2.0;
                    mask = smoothstep(.52,.73,radius) * (1.0 - smoothstep(.84,1.0,radius));
                    mask *= lerp(.42,1.0,saturate(input.uv.y * 2.0));
                }
                return half4(input.color.rgb,input.color.a * mask);
            }
            ENDHLSL
        }
    }
}

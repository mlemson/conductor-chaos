Shader "ConductorChaos/DepotRailway"
{
    Properties { _Relief("Island relief", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Relief);
            SAMPLER(sampler_Relief);
            struct Varyings { float4 position : SV_POSITION; half3 tint : COLOR; float3 map : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, half4 color : COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.map = TransformObjectToWorld(position) + float3(0,8000,0);
                o.tint = color.rgb;
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.map;
                float2 light = p.xz + p.y * float2(.61,.34);
                float2 texel = 1.0 / float2(1408,1152);
                float2 uv = .5 + (light + .5) * texel;
                float shade = 0;
                [unroll] for (int i=0; i<4; i++)
                {
                    float2 d = float2((i==0 || i==2) ? -.85 : .85, i<2 ? -.85 : .85);
                    float height = SAMPLE_TEXTURE2D(_Relief,sampler_Relief,uv+d*texel).r * 382.5 - 90;
                    shade += saturate((height-p.y-2.7)*.22)*.25;
                }
                half3 col = input.tint * lerp(half3(1,1,1),half3(.39,.48,.69),shade);
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}

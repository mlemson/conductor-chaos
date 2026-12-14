Shader "ConductorChaos/Highland"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half4 _HighlandWeather; // set by HighlandWeather; alpha 0 (unset) leaves the facets untouched
            struct Varyings { float4 position : SV_POSITION; half3 color : COLOR; float fog : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings Vert(float3 position : POSITION, half4 color : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.color = color.rgb;
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                // Keep the painted facets under the same directional shadows as the terrain.
                half shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                shadow = lerp(shadow, 1.0h, GetMainLightShadowFade(input.world));
                half3 tint = lerp(half3(.60h,.66h,.82h), half3(1,1,1), shadow);
                tint *= lerp(half3(1,1,1), _HighlandWeather.rgb, _HighlandWeather.a);
                return half4(MixFog(input.color*tint,input.fog),1);
            }
            ENDHLSL
        }
        UsePass "ConductorChaos/StylizedTerrain/ShadowCaster"
    }
}

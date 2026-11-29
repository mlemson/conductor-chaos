Shader "ConductorChaos/WeatherSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (.15,.18,.32,1)
        _Horizon ("Horizon", Color) = (.45,.50,.62,1)
        _Below ("Below horizon", Color) = (.29,.34,.43,1)
        _SunTint ("Sun tint", Color) = (1,.66,.4,1)
        _SunDirection ("Sun direction", Vector) = (.71,.14,.69,0)
        _Drift ("Cloud drift", Vector) = (.5,.5,.02,0)
        _Cloudiness ("Cloud cover", Range(0,1)) = .9
        _SunDisk ("Sun disc", Range(0,1)) = 0
        _Flash ("Sky illumination", Range(0,.15)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _Horizon, _Below, _SunTint;
                float4 _SunDirection, _Drift;
                float _Cloudiness, _SunDisk, _Flash;
            CBUFFER_END

            struct Input { float4 positionOS : POSITION; };
            struct Output { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Output Vert(Input input)
            {
                Output output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031,.1397));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            float CloudNoise(float2 samplePosition)
            {
                float2 tile = floor(samplePosition);
                float2 inside = frac(samplePosition);
                inside = inside * inside * (3.0 - 2.0 * inside);
                return lerp(lerp(Hash(tile), Hash(tile + float2(1,0)), inside.x),
                            lerp(Hash(tile + float2(0,1)), Hash(tile + 1.0), inside.x), inside.y);
            }

            half4 Frag(Output input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float height = saturate(direction.y);
                half3 colour = lerp(_Horizon.rgb, _Zenith.rgb, saturate(pow(height, .66) * 1.14));
                colour = lerp(colour, _Below.rgb, saturate(-direction.y * 4.0));
                float towardSun = saturate(dot(direction, normalize(_SunDirection.xyz)));
                float glow = pow(towardSun, 11.0) * smoothstep(-.08,.16,direction.y);
                colour += _SunTint.rgb * glow * lerp(.34,.09,_Cloudiness) * _SunDisk;
                half disk = smoothstep(.9993,.99966,towardSun) * _SunDisk;
                colour = lerp(colour, _SunTint.rgb * 1.25, disk);

                // Broad, layered cloud shelves. The soft edges keep the shapes stable against thin mountain silhouettes.
                float2 plane = direction.xz / (height + .28);
                plane = plane * 2.6 + _Drift.xy * (_Time.y * _Drift.z);
                float billow = CloudNoise(plane) * .66 + CloudNoise(plane * 2.1 + 4.7) * .26
                    + CloudNoise(plane * 4.4 - 5.2) * .08;
                float cutoff = lerp(.57,.28,_Cloudiness);
                float cover = smoothstep(cutoff - .04,cutoff + .10,billow) * smoothstep(.0,.19,direction.y);
                float shelf = smoothstep(cutoff + .03,cutoff + .26,billow);
                half3 darkShelf = _Zenith.rgb * lerp(.65,.53,_Cloudiness);
                half3 brightRim = lerp(_Horizon.rgb * .72, _SunTint.rgb * .78, glow * _SunDisk * .75);
                half3 cloud = lerp(brightRim, darkShelf, shelf);
                colour = lerp(colour, cloud, cover * lerp(.66,.97,_Cloudiness));
                colour += half3(.73,.81,1.0) * _Flash * lerp(.4,1.0,cover);
                return half4(colour,1);
            }
            ENDHLSL
        }
    }
}

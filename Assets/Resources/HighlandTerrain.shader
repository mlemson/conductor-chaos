Shader "ConductorChaos/HighlandTerrain"
{
    Properties
    {
        _Splat0 ("Gras", 2D) = "white" {}
        _Splat1 ("Bergrots", 2D) = "white" {}
        _Splat2 ("Zand", 2D) = "white" {}
        _Splat3 ("Sneeuw", 2D) = "white" {}
        _DryRock ("Zandsteen", 2D) = "white" {}
        _Ramp0 ("Grass shadow", Color) = (.337, .427, .227, 1)
        _Ramp1 ("Grass shade", Color) = (.420, .498, .220, 1)
        _Ramp2 ("Grass midtone", Color) = (.545, .624, .231, 1)
        _Ramp3 ("Grass light", Color) = (.631, .690, .267, 1)
        _Ramp4 ("Grass highlight", Color) = (.678, .737, .290, 1)
        _RampShift ("Ramp shift", Float) = .02
        _Cells ("Cells", Float) = .8
        _CellSize ("Cell size", Float) = .9
        _Rim ("Rim", Float) = .32
        _Spec ("Specular", Float) = .55
        _RimColor ("Rim color", Color) = (.70, .77, .95, 1)
        _ShadowTint ("Shadow tint", Color) = (.78, .82, 1, 1)
        _ReceiveShadowsF ("Receive shadows", Float) = 1
        _DetailNear ("Near detail", Float) = .35
        _DetailFadeStart ("Near range", Float) = 10
        _DetailFadeEnd ("Far range", Float) = 45
        _GrassDetect ("Grass detect", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "../Art/Shaders/StylizedTerrainCommon.hlsl"

            TEXTURE2D(_DryRock);


            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 weights : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half fog : TEXCOORD3;
                half4 weights : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.world);
                output.local = input.positionOS;
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.weights = input.weights;
                return output;
            }

            // Mottling follows broad angular planes. Keep it independent of the fine
            // campaign detail so the slope still reads from the opposite bank.
            float Facet(float2 p)
            {
                p.x += p.y * .47;
                float2 tile = floor(p);
                float2 f = frac(p);
                tile += step(1., f.x + f.y) * .5;
                float3 h = frac(tile.xyx * float3(.1031, .1030, .0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z) - .5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normal);
                float range = distance(_WorldSpaceCameraPos.xyz, input.world);
                half exposed = (1 - smoothstep(.56, .97, normal.y)) * (1 - input.weights.a);
                half3 face = normalize(cross(ddy(input.world), ddx(input.world)));
                normal = normalize(lerp(normal, face.y < 0 ? -face : face, exposed * .29h));
                half3 view = normalize(GetWorldSpaceViewDir(input.world));
                Light light = GetMainLight(TransformWorldToShadowCoord(input.world));
                half shadow = lerp(1, light.shadowAttenuation,
                    _ReceiveShadowsF * (1 - GetMainLightShadowFade(input.world)));
                half band, cell;
                half3 grass = CC_GrassColor(input.world, normal, view, light, shadow, band, cell);
                // Replace small high-contrast lawn cells by the same smooth lit ramp
                // on the far bank. Retain the kit's variation at walking distance.
                half distant = smoothstep(60, 190, range);
                grass = lerp(grass, CC_SampleRamp(lerp(.34h,.94h,band)), distant * .78h);
                cell = lerp(cell, .5h, distant);
                half up = normal.y * .5 + .5;
                half fade = 1 - smoothstep(_DetailFadeStart, max(_DetailFadeEnd, _DetailFadeStart + .01),
                                            range);
                half detail = _DetailNear * fade;

                // Use the campaign layer shading. Our mesh supplies layer weights as vertex
                // colours instead of TerrainData, and the steep faces need vertical UVs.
                float2 flat = input.local.xz;
                float2 wall = abs(normal.x) > abs(normal.z) ? input.local.zy : input.local.xy;
                half slope = 1 - smoothstep(.28, .60, normal.y);
                half3 turf = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, flat * _Splat0_ST.xy).rgb;
                half3 rock = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, flat * _Splat1_ST.xy).rgb;
                rock = lerp(rock, SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, wall * _Splat1_ST.xy).rgb, slope);
                half3 sand = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, flat * _Splat2_ST.xy).rgb;
                half3 dry = SAMPLE_TEXTURE2D(_DryRock, sampler_Splat0, wall * .125).rgb;
                half3 snow = SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, flat * _Splat3_ST.xy).rgb;
                half3 turfMid = CC_Average(TEXTURE2D_ARGS(_Splat0, sampler_Splat0), flat);
                half3 rockMid = CC_Average(TEXTURE2D_ARGS(_Splat1, sampler_Splat0), flat);
                half3 sandMid = CC_Average(TEXTURE2D_ARGS(_Splat2, sampler_Splat0), flat);
                half3 dryMid = CC_Average(TEXTURE2D_ARGS(_DryRock, sampler_Splat0), flat);
                half3 snowMid = CC_Average(TEXTURE2D_ARGS(_Splat3, sampler_Splat0), flat);
                half broad = 1 - smoothstep(56, 165, range);
                float2 plane = flat + input.local.y * float2(.41, .83);
                half facet = Facet(plane * .31) * broad;
                half4 w = input.weights;
                // Break the grass/earth boundary on slopes without stippling the meadows.
                w.g *= 1 + exposed * (.52h + facet * .84h);
                w *= w;
                half shoulder = saturate(exposed + 1.65h * w.g) * (1 - input.weights.a);
                half relief = facet * (.12h + .16h * shoulder) * (1 - input.weights.a);
                // Broad, gently folded sandstone beds. Only the exposed red faces
                // carry the seams, with a filtered edge as they recede.
                float bed = input.local.y + 1.5 * sin(flat.x * .053) + 1.1 * sin(flat.y * .097);
                float layer = frac(bed / 16);
                float edge = min(.085, .014 + fwidth(bed) / 16);
                half seam = smoothstep(.095 - edge, .095 + edge, abs(layer - .14));
                half strata = 1 - .16h * (1 - seam) + .065h * (1 - smoothstep(.30, .33, abs(layer - .56)));
                half stone = lerp(1, strata, slope * (1 - smoothstep(100, 235, range)));
                dry *= stone;
                dryMid *= stone;
                w /= max(dot(w, half4(1, 1, 1, 1)), .01h);
                // Cool the wet sand without recolouring the red sandstone or snow.
                half shore = 1 - smoothstep(4, 12, input.local.y);
                half3 sandTint = lerp(half3(1,1,1), half3(.69h,.79h,.97h), shore);
                sand *= sandTint;
                sandMid *= sandTint;
                // North of Spiegelmeer the stone picks up the blue of the nearby peaks.
                half alpine = smoothstep(300,390,flat.y) * (1-smoothstep(245,355,abs(flat.x)));
                half3 granite = lerp(half3(1,1,1), half3(.61h,.85h,1.26h), alpine);
                rock *= granite;
                rockMid *= granite;
                half3 color = w.r * CC_LayerColor(turf, turfMid, detail, grass, band, up, cell)
                    + w.g * CC_LayerColor(rock, rockMid, detail, grass, band, up, cell)
                    + w.b * CC_LayerColor(lerp(sand, dry, slope), lerp(sandMid, dryMid, slope), detail, grass, band, up, cell)
                    + w.a * CC_LayerColor(snow, snowMid, detail, grass, band, up, cell);
                // Keep the sunny grass warm and the shaded banks cool, even at grazing angles.
                half meadow = w.r * (1 - w.a);
                half3 tint = lerp(half3(.83h, .93h, 1.06h), half3(.98h, 1.0h, .97h), band);
                // Long slopes need a soft directional cue beyond the shadow cascades.
                // Keep the campaign ramp for the grass beside the train.
                half away = distant * meadow;
                half facing = saturate(.5h + dot(normal.xz,light.direction.xz)*2.1h);
                half3 slopeTint = lerp(half3(.53h,.72h,.98h),half3(.90h,.98h,1.19h),facing);
                color *= lerp(half3(1,1,1), tint, meadow);
                color = lerp(color, color*slopeTint + half3(.012h,.025h,.069h), away);
                // Far hills: lit like the mountain facets in Highland.shader, one palette midtone per
                // layer (grass, mountain, cliff / desert_rock, snow) on the flat triangle normal.
                half far = smoothstep(120, 250, range);
                half3 up3 = normalize(lerp(normal, face.y < 0 ? -face : face, .35h));
                half sun = .61h + .49h * saturate(dot(up3, light.direction));
                // Clean, curved grass/rock edges: the 4 m triangles are too small to carry them.
                half crag = (w.r + w.g) * smoothstep(.48h, .64h, w.g / max(w.r + w.g, .01h));
                half3 flatTint = (w.r + w.g - crag) * half3(.545h,.624h,.231h) + crag * half3(.455h,.498h,.702h)
                    + w.b * lerp(half3(.792h,.584h,.478h), half3(.773h,.396h,.329h), slope)
                    + w.a * half3(.875h,.902h,.953h);
                half3 flatColor = SRGBToLinear(flatTint * half3(sun, sun, sun*.87h + .13h))
                    * lerp(half3(.60h,.66h,.82h), half3(1,1,1), shadow);
                color = lerp(color, flatColor, far);
                half shade = saturate(1 - dot(input.weights, half4(1,1,1,1)));
                color *= 1 - shade * half3(1,.82h,.48h) * smoothstep(25,60,range);
                return half4(MixFog(color * (1 + relief), input.fog), 1);
            }
            ENDHLSL
        }

        UsePass "ConductorChaos/StylizedTerrain/ShadowCaster"

        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 DepthVert(float3 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position); }
            half4 DepthFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}

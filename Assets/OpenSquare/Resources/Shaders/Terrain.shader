// Terrain colour from height and slope: sea floor, beach, grass, rock, snow,
// and the bare bank a play-time reservoir leaves as it falls (uv1.x, issue #392).
// uv1.y is the depth of water standing over the ground (lakes, rivers, reservoirs and the sea), for the
// contour lines drawn on their beds (issue #413). Ground below sea level is a bed only with water over it: a polder or
// a dry basin is land (issue #1820). uv1.z is how far the drawn water stands over the ground, under 0 on dry ground.
// The bores of tunnels are cut out of it near their mouths (#1679, TunnelHoles.hlsl): in every pass, so neither the ground's
// colour, its shadow nor its depth stands in an open mouth. TerrainRenderer draws only the chunks with a mouth near the
// camera with _OS_GROUND_HOLES.
// Lives under Resources so player builds always include it.
Shader "OpenSquare/Terrain"
{
    Properties
    {
        _SeaLevel ("Sea level", Float) = 0
        _SnowLine ("Snow line", Float) = 1800
        _OverlayTex ("Overlay", 2D) = "black" {}
        _OverlayRect ("Overlay origin (xy) and 1/size (zw)", Vector) = (0, 0, 1, 1)
        _OverlayStrength ("Overlay strength", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // Chunk skirts are seen from either side.
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            // Cloud shadows: the main light's cookie (SkyLayersPresenter).
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_local_fragment _ _OS_GROUND_HOLES

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
                float _SnowLine;
                float4 _OverlayRect;
                float _OverlayStrength;
            CBUFFER_END

            #include "TunnelHoles.hlsl"

            // Sky and weather (SkyPresenter). _OsSkyActive is 0 in the menu and in tests.
            float _OsSkyActive;
            float _OsSnowLine;
            float _OsSnowCover;
            float _OsWetness;
            float4 _OsGrassTint;

            // Contour lines (TerrainContours, issue #413): the interval in metres (0 = off), a major line every
            // this many, and the colours (rgb) with their strength (a) on land and on a bed under water.
            float _OsContourMinor;
            float _OsContourMajorEvery;
            float4 _OsContourColour;
            float4 _OsContourBedColour;

            // The view without the water surface (WaterView, issue #1267): 1 while the water is hidden, the sea's
            // level now (TerrainRenderer) and the depth between two lines drawn on the bed, metres.
            float _OsWaterHidden;
            float _TideLevel;
            float _OsBedBand;

            // The land cover's tint (WoodsPresenter, issue #956): woods, heath, marsh and rock seen from afar,
            // where their trees are no longer drawn. rgb the colour, a how much it covers the ground; one texel per
            // cell of _OsCoverRect (x, z of the corner, 1 / width, 1 / length). _OsCoverActive is 0 with no cover
            // drawn; the tint grows from _OsCoverFade.x to _OsCoverFade.y metres from the camera.
            float _OsCoverActive;
            float4 _OsCoverRect;
            float4 _OsCoverFade;
            TEXTURE2D(_OsCoverTex);
            SAMPLER(sampler_linear_clamp);

            // The bare ground of the climate and the rock (GroundLookPresenter, issue #961): desert sand and stone, salt,
            // lava and red earth. rgb the colour, a how much of the grass it hides; laid out as the cover's tint.
            // _OsGroundActive is 0 until it is filled. _OsPerennialSnow is the height over which snow lies all year,
            // metres above the sea; 0 when not known, and _SnowLine is used.
            float _OsGroundActive;
            float4 _OsGroundRect;
            TEXTURE2D(_OsGroundTex);
            // How much of a beach low ground is, by its distance from the sea (SeaShore, issue #1820); laid out and filled with _OsGroundTex.
            TEXTURE2D(_OsShoreTex);
            float _OsPerennialSnow;

            TEXTURE2D(_OverlayTex);
            SAMPLER(sampler_point_clamp);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // x: bare bank of play-time water, 0 to 1; y: depth of water over the ground, metres
                // z: how far the drawn water stands over the ground, metres, under 0 on dry ground
                // (TerrainRenderer sets them on every chunk).
                float3 uv1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                float bank : TEXCOORD3;
                float waterDepth : TEXCOORD4;
                float waterOver : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                output.bank = saturate(input.uv1.x);
                output.waterDepth = max(input.uv1.y, 0.0);
                output.waterOver = input.uv1.z;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                #if defined(_OS_GROUND_HOLES)
                    OsClipHoles(input.positionWS);
                #endif

                float3 n = normalize(input.normalWS);
                float h = input.positionWS.y - _SeaLevel;
                float slope = 1.0 - n.y;
                float2 xz = input.positionWS.xz;
                float variation = ValueNoise(xz * 0.02) * 0.6 + ValueNoise(xz * 0.13) * 0.4;

                // Under water below the sea. The water is at the mean sea level, whatever the tide, so the shore the tide lays
                // bare stays a bed. Its height over the ground is under 0 at a dry vertex, so the bed ends where the ground
                // comes out of the water and not at the next vertex, which is 64 m or more away in a coarse chunk.
                bool bed = h < 0.0 && input.waterOver > 0.0;

                half3 seabed = lerp(half3(0.42, 0.40, 0.32), half3(0.20, 0.24, 0.22), saturate(input.waterDepth / 30.0));
                half3 sand = half3(0.76, 0.70, 0.52);
                half3 grass = lerp(half3(0.30, 0.44, 0.20), half3(0.40, 0.50, 0.24), variation);
                half3 highGrass = half3(0.36, 0.40, 0.25);
                half3 rock = lerp(half3(0.42, 0.40, 0.37), half3(0.52, 0.50, 0.47), variation);
                half3 snow = half3(0.93, 0.94, 0.97);

                bool sky = _OsSkyActive > 0.5;
                // The season's grass (green when wet, straw in a dry summer) and the weather's snow line.
                grass *= sky ? _OsGrassTint.rgb : half3(1, 1, 1);
                highGrass *= sky ? lerp(half3(1, 1, 1), _OsGrassTint.rgb, 0.5) : half3(1, 1, 1);
                float perennial = _OsPerennialSnow > 0.5 ? _OsPerennialSnow : _SnowLine;
                float snowLine = sky ? min(perennial, max(_OsSnowLine, 0.0)) : perennial;

                half3 albedo = lerp(grass, highGrass, saturate(h / max(perennial, 1.0)));
                // All low ground is taken for a shore until it is known how far the sea is.
                float beach = _OsGroundActive > 0.5 ? SAMPLE_TEXTURE2D(_OsShoreTex, sampler_linear_clamp, (xz - _OsGroundRect.xy) * _OsGroundRect.zw).r : 1.0;
                // The bare ground of the climate and the rock (#961), on the level and, paler, in its cliffs.
                if (_OsGroundActive > 0.5 && !bed)
                {
                    half4 bare = SAMPLE_TEXTURE2D(_OsGroundTex, sampler_linear_clamp, (xz - _OsGroundRect.xy) * _OsGroundRect.zw);
                    half3 earth = bare.rgb * (0.86 + 0.24 * variation);
                    albedo = lerp(albedo, earth, bare.a);
                    rock = lerp(rock, earth * 0.85, bare.a * 0.6);
                }

                // Sand along the sea; dry land below it lies behind a dyke or in a basin and has its own ground, and so has
                // land near sea level far from the sea.
                float inland = h < 0.0 ? smoothstep(0.0, 0.5, -h) : smoothstep(0.5, 3.0 + variation * 2.0, h);
                albedo = lerp(albedo, sand, (1.0 - inland) * beach);
                albedo = lerp(albedo, rock, smoothstep(0.35, 0.55, slope + variation * 0.08));
                float snowAmount = smoothstep(snowLine - 150.0, snowLine + 150.0, h + variation * 120.0) * (1.0 - smoothstep(0.45, 0.65, slope));
                // Snow lying in the lowlands after a snowfall, patchy where it is thin.
                float lying = sky ? saturate(_OsSnowCover * 1.6 - variation * 0.6) * (1.0 - smoothstep(0.5, 0.7, slope)) : 0.0;
                snowAmount = max(snowAmount, !bed ? lying : 0.0);
                albedo = lerp(albedo, snow, snowAmount);
                albedo = bed ? seabed : albedo;
                // Ground a reservoir covers when full but not now: bare, silty bank, no grass or snow.
                half3 bankMud = lerp(half3(0.47, 0.42, 0.34), half3(0.38, 0.34, 0.28), variation);
                albedo = lerp(albedo, bankMud, smoothstep(0.0, 0.25, input.bank));
                // Woods, heath, marsh and rock (#956): a light shade under the drawn trees, their canopy's colour beyond them.
                if (_OsCoverActive > 0.5 && !bed)
                {
                    float2 coverUv = (xz - _OsCoverRect.xy) * _OsCoverRect.zw;
                    half4 cover = SAMPLE_TEXTURE2D(_OsCoverTex, sampler_linear_clamp, coverUv);
                    float far = smoothstep(_OsCoverFade.x, _OsCoverFade.y, distance(input.positionWS, _WorldSpaceCameraPos));
                    half3 canopy = cover.rgb * (0.85 + 0.3 * variation);
                    albedo = lerp(albedo, canopy, cover.a * (0.3 + 0.7 * far) * (1.0 - snowAmount * 0.6));
                }
                // Wet ground is darker.
                albedo *= sky ? 1.0 - 0.25 * _OsWetness * (1.0 - snowAmount) : 1.0;
                // Flat colours read as pastel under URP's bright ambient; deepen them.
                albedo *= 0.72;

                // Map overlay (land-use plan and the like), one texel per layer cell.
                if (_OverlayStrength > 0.0)
                {
                    float2 uv = (input.positionWS.xz - _OverlayRect.xy) * _OverlayRect.zw;
                    half4 overlay = SAMPLE_TEXTURE2D(_OverlayTex, sampler_point_clamp, uv);
                    albedo = lerp(albedo, overlay.rgb * 0.8, overlay.a * _OverlayStrength);
                }

                // The water hidden (#1267): beds coloured by the depth of the water over them, pale where shallow,
                // deep blue where deep, with a thin line every _OsBedBand metres. The sea's depth follows the tide.
                if (_OsWaterHidden > 0.5 && input.waterDepth > 0.05)
                {
                    // The sea's surface lies at sea level; inland water below the sea has its own.
                    float bedDepth = h < 0.0 && h + input.waterDepth > -0.05 ? max(_TideLevel - input.positionWS.y, 0.0) : input.waterDepth;
                    half3 shallowBed = half3(0.80, 0.76, 0.58);
                    half3 deepBed = half3(0.08, 0.20, 0.36);
                    half3 bed = lerp(shallowBed, deepBed, saturate(sqrt(bedDepth / 60.0)));
                    float band = max(_OsBedBand, 0.5);
                    float fwBed = max(fwidth(bedDepth / band), 1e-4);
                    float toBand = abs(frac(bedDepth / band - 0.5) - 0.5) / fwBed;
                    float bandLine = (1.0 - smoothstep(0.0, 1.0, toBand - 0.5)) * saturate((1.0 / fwBed - 3.0) / 3.0);
                    albedo = lerp(bed, bed * 0.45, bandLine * 0.8) * (0.85 + 0.15 * variation);
                }

                // Contour lines: one pass, from the height of this pixel. Lines closer than a few pixels fade out
                // (far away, or on a cliff), so they never turn the ground to noise.
                if (_OsContourMinor > 0.0)
                {
                    float fw = max(fwidth(h), 1e-4);
                    float major = _OsContourMinor * max(_OsContourMajorEvery, 1.0);
                    float toMinor = abs(frac(h / _OsContourMinor - 0.5) - 0.5) * _OsContourMinor / fw;
                    float toMajor = abs(frac(h / major - 0.5) - 0.5) * major / fw;
                    float minorLine = (1.0 - smoothstep(0.0, 1.0, toMinor - 0.5)) * 0.6;
                    float majorLine = 1.0 - smoothstep(0.0, 1.0, toMajor - 1.0);
                    float stroke = max(minorLine, majorLine) * saturate((_OsContourMinor / fw - 3.0) / 3.0);
                    // The bed's colour under any water, the sea's and a lake's or river's above sea level alike.
                    float4 contour = bed || input.waterDepth > 0.05 ? _OsContourBedColour : _OsContourColour;
                    albedo = lerp(albedo, contour.rgb, stroke * contour.a);
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                #if defined(_LIGHT_COOKIES)
                    light.color *= SampleMainLightCookie(input.positionWS);
                #endif
                half3 ambient = SampleSH(n);
                half diffuse = saturate(dot(n, light.direction));
                half3 color = albedo * (ambient + light.color * diffuse * light.shadowAttenuation);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // As URP/Lit's own ShadowCaster and DepthOnly passes, with the tunnels' holes.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_local_fragment _ _OS_GROUND_HOLES

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
                float _SnowLine;
                float4 _OverlayRect;
                float _OverlayStrength;
            CBUFFER_END

            #include "TunnelHoles.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, normalWS, lightDirectionWS)));
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                #if defined(_OS_GROUND_HOLES)
                    OsClipHoles(input.positionWS);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_local_fragment _ _OS_GROUND_HOLES

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
                float _SnowLine;
                float4 _OverlayRect;
                float _OverlayStrength;
            CBUFFER_END

            #include "TunnelHoles.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings DepthVert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                #if defined(_OS_GROUND_HOLES)
                    OsClipHoles(input.positionWS);
                #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}

// The inside of a tunnel's bore (#1679): lining, floor, walkways and lamps, as TunnelInsides.Build makes them. Its light
// does not come from the scene: the daylight fades in from the mouths by the way to them, and the lamps light the walls
// between them. Drawn after the opaque city and after TunnelDark has darkened what stands inside, so it is not darkened
// twice; it writes depth, so what is drawn later (glows, water) stands right in it.
// Lives under Resources so player builds always include it.
Shader "OpenSquare/TunnelInside"
{
    Properties
    {
        _LampGlow ("Brightness of a burning lamp", Float) = 1.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-15" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Inside"
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _OS_GROUND_HOLES
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _LampGlow;
            CBUFFER_END

            #include "TunnelHoles.hlsl"
            #include "TunnelLight.hlsl"

            // 1 while the camera is in a tunnel (TunnelPresenter): no haze between it and the walls.
            float _OsCameraInTunnel;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // Metres to the daylight, metres along the bore, how bright its lamps are (0 dark), metres between them.
                float4 light : TEXCOORD0;
                // rgb; w 1 for a burning lamp, or minus the length of the lining's rings.
                float4 colour : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 light : TEXCOORD2;
                float4 colour : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.light = input.light;
                output.colour = input.colour;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                #if defined(_OS_GROUND_HOLES)
                    OsClipHoles(input.positionWS);
                #endif

                half3 albedo = input.colour.rgb;
                half3 n = normalize(input.normalWS);
                if (input.colour.w > 0.5)
                {
                    return half4(albedo * _LampGlow, 1.0);
                }

                // The joints between a bored lining's rings; gone where they would be thinner than a pixel.
                float ring = -input.colour.w;
                if (ring > 0.3)
                {
                    float at = input.light.y / ring;
                    float off = abs(frac(at + 0.5) - 0.5) * ring;
                    float wide = max(fwidth(input.light.y), 1e-4);
                    albedo *= 1.0 - 0.35 * (1.0 - smoothstep(0.015, 0.03 + wide, off)) * saturate(0.25 / wide);
                }

                // Lamps hang midway between multiples of their spacing: lighter under each, evened out far away.
                float spacing = max(input.light.w, 1.0);
                float change = max(fwidth(input.light.y / spacing), 1e-4);
                float wave = 0.28 * cos(6.2831853 * (input.light.y / spacing - 0.5)) * saturate((0.5 - change) * 4.0);
                half lamps = OsTunnelLamps(input.light.x, input.light.z) * (1.0 + wave * min(input.light.z, 1.0));
                // Walls and floor a little lighter than the roof the lamps hang under.
                lamps *= 0.92 + 0.12 * n.y;
                half3 day = SampleSH(half3(0.0, 1.0, 0.0)) * OsTunnelDaylight(input.light.x);
                half3 colour = albedo * max(day, lamps * half3(1.0, 0.96, 0.88));

                colour = lerp(MixFog(colour, input.fogFactor), colour, saturate(_OsCameraInTunnel));
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }
}

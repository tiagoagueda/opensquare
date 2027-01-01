// A reference picture laid on the ground to trace (issue #700): the terrain's own
// chunks, and their water, drawn again (TerrainRenderer.GroundPictures) with the
// picture placed by map position. Same meshes, same vertices: the picture lies
// exactly on the ground at every level of detail and roads, whose surface is a
// little higher, cover it. Fogged as the ground is; unlit, so a plan reads at night.
// Cut open at tunnels' mouths with the ground under it (#1679).
// Lives under Resources so player builds always include it.
Shader "OpenSquare/ReferenceImage"
{
    Properties
    {
        _BaseMap ("Picture", 2D) = "white" {}
        _Opacity ("Opacity", Range(0, 1)) = 0.5
        _Centre ("Middle (map x, z)", Vector) = (0, 0, 0, 0)
        _Sides ("Along its width (xy) and height (zw), over their lengths", Vector) = (0.01, 0, 0, 0.01)
        _OnWater ("1 on the water's surface", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Picture"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            // By the depth buffer's smallest step only: a bias by slope would lift it over the roads far off.
            Offset 0, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _Centre;
                float4 _Sides;
                float _Opacity;
                float _OnWater;
            CBUFFER_END

            // No holes unless the chunk's own values are set for the draw (TerrainRenderer.DrawPictures).
            #include "TunnelHoles.hlsl"

            // The sea's level now, as in Water.shader.
            float _TideLevel;

            struct Attributes
            {
                float4 positionOS : POSITION;
                // The water mesh's: 1 = open sea, at the tide's level; 2 = river near its mouth, never below it.
                float2 tidal : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 fromCentre : TEXCOORD0;
                float fogFactor : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = input.positionOS.xyz;
                if (_OnWater > 0.5)
                {
                    if (input.tidal.x > 1.5) p.y = max(p.y, _TideLevel);
                    else if (input.tidal.x > 0.5) p.y = _TideLevel;
                }

                VertexPositionInputs position = GetVertexPositionInputs(p);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.fromCentre = position.positionWS.xz - _Centre.xy;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                OsClipHoles(input.positionWS);
                float2 uv = float2(dot(input.fromCentre, _Sides.xy), dot(input.fromCentre, _Sides.zw)) + 0.5;
                half4 colour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                clip(0.5 - abs(uv - 0.5));
                colour.rgb = MixFog(colour.rgb, input.fogFactor);
                colour.a *= _Opacity;
                return colour;
            }
            ENDHLSL
        }
    }
}

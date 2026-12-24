// Ground stamps (#702): manhole covers, cracks, stains and leaves laid on the
// ground and on roads, from one atlas made in code (Core/Surfaces/SurfaceStamps).
// Alpha-blended over what they lie on, lit and shadowed as it is, with the
// sun's highlight by how much each stamp shines (in the second texture
// coordinate); fogged with distance. Drawn by SurfaceLayerPresenter. Lives under
// Resources so player builds always include it.
Shader "OpenSquare/SurfaceStamps"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SurfaceStamps"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 gloss : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 uvGloss : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uvGloss = float3(input.uv, input.gloss.x);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 stamp = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvGloss.xy);
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half lit = saturate(dot(n, sun.direction)) * sun.shadowAttenuation;
                half3 h = normalize(sun.direction + v);
                half gloss = input.uvGloss.z;
                half highlight = pow(saturate(dot(n, h)), lerp(8.0, 96.0, gloss)) * gloss * lit;
                half3 colour = stamp.rgb * (SampleSH(n) + sun.color * lit) + sun.color * highlight;
                return half4(MixFog(colour, input.fogFactor), stamp.a);
            }
            ENDHLSL
        }
    }
}

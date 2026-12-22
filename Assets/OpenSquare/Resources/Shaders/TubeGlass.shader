// The glass tube's glass (#1179): the upper half of a glass-topped vacuum
// tube, see-through so its pods are seen running inside. Tinted, alpha-
// blended, a little more opaque and mirror-like at a grazing look (Fresnel),
// with the sun's highlight; lit by the sun and the sky's ambient light,
// fogged with distance. Drawn as one submesh of the road chunks' meshes
// (RoadMeshPresenter). Lives under Resources so player builds always include
// it.
Shader "OpenSquare/TubeGlass"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.70, 0.84, 0.90, 1)
        _Opacity ("Opacity looking straight through", Range(0, 1)) = 0.18
        _EdgeOpacity ("Opacity at a grazing look", Range(0, 1)) = 0.75
        _Shine ("Highlight sharpness", Float) = 96
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "TubeGlass"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Opacity;
                half _EdgeOpacity;
                float _Shine;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light sun = GetMainLight();
                half3 ambient = SampleSH(n);

                // Fresnel: glass seen edge-on reflects more and shows less of what is behind it.
                half facing = saturate(dot(n, v));
                half fresnel = pow(1.0 - facing, 4.0);
                half alpha = lerp(_Opacity, _EdgeOpacity, fresnel);

                half3 h = normalize(sun.direction + v);
                half highlight = pow(saturate(dot(n, h)), _Shine) * saturate(dot(n, sun.direction) * 4.0);
                half3 colour = _Tint.rgb * (ambient + sun.color * saturate(dot(n, sun.direction)) * 0.35) + sun.color * highlight;
                alpha = saturate(alpha + highlight);

                colour = MixFog(colour, input.fogFactor);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }
}

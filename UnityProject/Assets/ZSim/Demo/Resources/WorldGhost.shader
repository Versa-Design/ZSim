// The ghost of the rider's best: a see-through rider, unlit, tinted, brighter towards its silhouette (a rim
// term), alpha-blended over the world. It writes depth, so the ghost's own far parts do not show through its near ones.
// No textures and no shader features: it ships from the Resources folder and its material is made at run time
// (GhostRider.cs). Hand-written like the world shaders.
Shader "ZSim/World/Ghost"
{
    Properties
    {
        _BaseColor ("Tint and opacity", Color) = (0.62, 0.83, 1, 0.38)
        _Rim ("Rim sharpness", Range(0.5, 6)) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Rim;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewWS = GetWorldSpaceViewDir(position.positionWS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half facing = saturate(dot(normalize(input.normalWS), normalize(input.viewWS)));
                half rim = pow(1.0h - facing, _Rim);
                half3 colour = _BaseColor.rgb * (0.55h + (0.9h * rim));
                return half4(colour, saturate(_BaseColor.a + (rim * 0.45h)));
            }
            ENDHLSL
        }
    }
}

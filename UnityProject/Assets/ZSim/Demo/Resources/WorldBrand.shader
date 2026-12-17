// The logos of the ride world: a flat graphic on a quad a little in front of its board, banner or flag,
// lit like the world shader (wrapped diffuse from the main light with its shadows, the ambient probe) so it sits on the
// board in sun and in shade, with fog, alpha-blended. The texture is the logo as the brand files give it; _Solid paints
// it in the tint through its alpha (RooDol in black on a white board). No shader features: it ships from the Resources
// folder and its materials are made at run time (BrandProps.cs). Hand-written like the other world shaders.
Shader "ZSim/World/Brand"
{
    Properties
    {
        _BaseMap ("Logo", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Solid ("Paint the tint through the alpha", Range(0, 1)) = 0
        _Wrap ("Light wrap", Range(0, 1)) = 0.15
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Brand"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Solid;
            half _Wrap;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs position = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionWS = position.positionWS;
                o.positionHCS = position.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 logo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = lerp(logo.rgb, half3(1.0, 1.0, 1.0), _Solid) * _BaseColor.rgb;
                half3 n = normalize(i.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half diffuse = saturate((dot(n, light.direction) + _Wrap) / (1.0 + _Wrap));
                half3 lit = max(SampleSH(n), 0.0) + light.color * (diffuse * light.shadowAttenuation);
                half3 color = MixFog(albedo * lit, i.fogFactor);
                return half4(color, logo.a * _BaseColor.a);
            }
            ENDHLSL
        }
    }
}

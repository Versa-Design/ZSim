// Terrain of the generated world: the vertex colour says what grows where (grass, dry grass, soil, rock, sand; painted
// by WorldGround from slope, height, shore and noise) and one detail texture, sampled in world space at a near and a
// far scale and divided by its own mean colour, adds the grain without its hue and without visible tiling. Lighting
// as in ZSim/World/VertexColor: wrapped diffuse from the main light with shadows, ambient probe, occlusion, fog.
Shader "ZSim/World/Ground"
{
    Properties
    {
        _BaseMap ("Detail texture", 2D) = "gray" {}
        _NearScale ("Near tiling (1/m)", Float) = 0.17
        _FarScale ("Far tiling (1/m)", Float) = 0.019
        _Detail ("Detail strength", Range(0, 1)) = 0.8
        _Wrap ("Light wrap", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        float _NearScale;
        float _FarScale;
        half _Detail;
        half _Wrap;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 color : TEXCOORD2;
                half fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                #ifdef UNITY_COLORSPACE_GAMMA
                o.color = v.color.rgb;
                #else
                o.color = SRGBToLinear(v.color.rgb);
                #endif
                o.positionHCS = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                float2 uv = i.positionWS.xz;

                // The smallest mip is the texture's mean colour; dividing by it leaves the grain around 1.
                half3 mean = max(SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, uv * _NearScale, 14.0).rgb, 0.02);
                half3 nearGrain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv * _NearScale).rgb / mean;
                half3 farGrain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv.yx * _FarScale + 0.37).rgb / mean;
                // A second, rotated and larger far sample breaks the repeat of the first; beyond a few hundred metres the grain fades out.
                float2 turned = float2(uv.x * 0.8 - uv.y * 0.6, uv.x * 0.6 + uv.y * 0.8);
                half3 widerGrain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, turned * (_FarScale * 0.31) + 0.11).rgb / mean;
                farGrain = lerp(farGrain, widerGrain, 0.5);
                float distanceToEye = distance(i.positionWS, GetCameraPositionWS());
                half3 grain = lerp(nearGrain, farGrain, saturate((distanceToEye - 20.0) / 90.0));
                half grainLuma = dot(grain, half3(0.3, 0.55, 0.15));
                grain = lerp(half3(grainLuma, grainLuma, grainLuma), grain, 0.2);
                grain = clamp(grain, 0.45, 1.9);
                grain = lerp(grain, half3(1.0, 1.0, 1.0), saturate((distanceToEye - 250.0) / 450.0));
                half macro = clamp(dot(farGrain, half3(0.333, 0.333, 0.333)), 0.6, 1.5);
                half3 albedo = i.color * lerp(half3(1.0, 1.0, 1.0), grain, _Detail) * lerp(1.0, macro, 0.3);

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = dot(n, light.direction);
                half diffuse = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half3 ambient = max(SampleSH(n), 0.0);
                half directOcclusion = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor occlusion = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionHCS));
                ambient *= occlusion.indirectAmbientOcclusion;
                directOcclusion = occlusion.directAmbientOcclusion;
                #endif
                half3 color = albedo * (ambient + light.color * (diffuse * light.shadowAttenuation * directOcclusion));
                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            float4 vert(Attributes v) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(normalize(i.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}

// The generated world's one shader: vertex colour as albedo, wrapped
// diffuse from the main light with its shadows, the ambient probe, screen-space occlusion and fog, plus two vertex
// motions driven by vertex data: wind sway (colour alpha = how much a vertex moves, uv.x = phase) and cloth flutter
// along the normal (uv.y = distance from the fixed edge). No textures and no shader features, so every variant
// ships from the Resources folder and materials are made at run time. Hand-written like the sea shader.
Shader "ZSim/World/VertexColor"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Wind ("Wind sway (m)", Float) = 0
        _WindSpeed ("Wind speed", Float) = 1
        _Flutter ("Cloth flutter (m)", Float) = 0
        _Wrap ("Light wrap", Range(0, 1)) = 0.15
        _Glow ("Self light", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        float _Wind;
        float _WindSpeed;
        float _Flutter;
        half _Wrap;
        half _Glow;
        float _Cull;
        CBUFFER_END

        // See-through occluders (OccluderFade.cs): xyz = the point the camera looks at (its rider), w = the radius of
        // the clear corridor in metres; w = 0 switches it off for the camera being drawn.
        float4 _ZSimFocus;
        static const float ZSimBayer[16] = { 0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0 };

        // Dissolves, with a screen-door dither, what stands between the camera and its rider: inside a corridor of
        // radius w along the line from the camera to the focus, stopping short of the rider so the rider stays.
        void ClipOccluder(float3 positionWS, float4 positionCS)
        {
        #if !defined(ZSIM_NO_FADE)
            if (_ZSimFocus.w <= 0.0)
            {
                return;
            }

            float3 toFocus = _ZSimFocus.xyz - _WorldSpaceCameraPos;
            float length2 = dot(toFocus, toFocus);
            float focusDistance = sqrt(length2);
            if (focusDistance < 6.0)
            {
                return;
            }

            float t = dot(positionWS - _WorldSpaceCameraPos, toFocus) / length2;
            float along = t * focusDistance;
            if (along < 0.5 || along > focusDistance - 2.5)
            {
                return;
            }

            float r = length(positionWS - (_WorldSpaceCameraPos + toFocus * t));
            float amount = 1.0 - smoothstep(_ZSimFocus.w * 0.55, _ZSimFocus.w, r);
            // Fades in over the last metres before the rider instead of ending at a hard edge.
            amount *= saturate((focusDistance - 2.5 - along) / 3.0);
            if (amount <= 0.0)
            {
                return;
            }

            uint2 cell = uint2(positionCS.xy) & 3u;
            float threshold = (ZSimBayer[cell.y * 4u + cell.x] + 0.5) / 16.0;
            clip(threshold - amount);
        #endif
        }

        // Sway in the horizontal plane (slow gusts plus a little fast flutter) and cloth waves along the normal.
        float3 MoveVertex(float3 positionWS, float3 normalWS, float weight, float2 uv)
        {
            float t = _Time.y * _WindSpeed;
            float gust = 0.6 + 0.4 * sin(t * 0.7 + positionWS.x * 0.05 + positionWS.z * 0.04);
            float2 sway = float2(sin(t * 1.3 + uv.x + positionWS.x * 0.11), cos(t * 1.1 + uv.x * 1.7 + positionWS.z * 0.13));
            float shiver = sin(t * 5.3 + positionWS.x * 1.9 + positionWS.y * 2.3 + positionWS.z * 1.7) * 0.12;
            positionWS.xz += (sway * gust + shiver) * (_Wind * weight);
            float wave = sin(t * 6.0 - uv.y * 5.0 + uv.x) + 0.4 * sin(t * 9.7 - uv.y * 11.0 + uv.x * 2.3);
            positionWS += normalWS * (wave * _Flutter * weight);
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            // A variant without the see-through fade (and its clip) for far geometry.
            #pragma multi_compile_local _ ZSIM_NO_FADE
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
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
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 positionWS = MoveVertex(TransformObjectToWorld(v.positionOS.xyz), normalWS, v.color.a, v.uv);
                o.positionWS = positionWS;
                o.normalWS = normalWS;
                // Vertex colours are authored as sRGB values; the mesh stores them untouched.
                #ifdef UNITY_COLORSPACE_GAMMA
                o.color = v.color.rgb;
                #else
                o.color = SRGBToLinear(v.color.rgb);
                #endif
                o.positionHCS = TransformWorldToHClip(positionWS);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClipOccluder(i.positionWS, i.positionHCS);
                half3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(facing, n, -n);
                half3 albedo = i.color * _BaseColor.rgb;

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
                half3 lit = ambient + light.color * (diffuse * light.shadowAttenuation * directOcclusion);
                half3 color = albedo * lerp(lit, half3(1.0, 1.0, 1.0), _Glow);
                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_Cull]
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
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            float4 vert(Attributes v) : SV_POSITION
            {
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 positionWS = MoveVertex(TransformObjectToWorld(v.positionOS.xyz), normalWS, v.color.a, v.uv);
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
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            // A variant without the see-through fade (and its clip) for far geometry.
            #pragma multi_compile_local _ ZSIM_NO_FADE
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 positionWS = MoveVertex(TransformObjectToWorld(v.positionOS.xyz), normalWS, v.color.a, v.uv);
                o.positionWS = positionWS;
                o.positionHCS = TransformWorldToHClip(positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                ClipOccluder(i.positionWS, i.positionHCS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            // A variant without the see-through fade (and its clip) for far geometry.
            #pragma multi_compile_local _ ZSIM_NO_FADE
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 positionWS = MoveVertex(TransformObjectToWorld(v.positionOS.xyz), normalWS, v.color.a, v.uv);
                o.positionHCS = TransformWorldToHClip(positionWS);
                o.normalWS = normalWS;
                o.positionWS = positionWS;
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClipOccluder(i.positionWS, i.positionHCS);
                half3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(facing, n, -n);
                return half4(n, 0.0);
            }
            ENDHLSL
        }
    }
}

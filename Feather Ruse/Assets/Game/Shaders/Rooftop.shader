// The map's own shader. Its light is already baked, so this only adds what moves: bird shadows, fog, glow, and a baked
// reflection on metal and glass. Phones draw it much faster than URP's general lighting shaders.
Shader "Feather Ruse/Rooftop"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        [Toggle(_REFLECTIVE)] _Reflective("Reflective", Float) = 0
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        [HDR] _EmissionColor("Glow", Color) = (0, 0, 0)
        _EmissionMap("Glow texture", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Metallic;
            half _Smoothness;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local _REFLECTIVE
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 lightmapUV : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                DECLARE_LIGHTMAP_OR_SH(lightmapUV, sh, 1);
                float3 positionWS : TEXCOORD2;
                half4 sunAndFog : TEXCOORD3; // the sunlight a shadow would take away, and fog
                #if defined(_REFLECTIVE)
                half3 normalWS : TEXCOORD4;
                #endif
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                half3 normal = TransformObjectToWorldNormal(v.normalOS);
                OUTPUT_LIGHTMAP_UV(v.lightmapUV, unity_LightmapST, o.lightmapUV);
                #if !defined(LIGHTMAP_ON)
                o.sh = SampleSH(normal);
                #endif
                o.sunAndFog = half4(_MainLightColor.rgb * saturate(dot(_MainLightPosition.xyz, normal)), ComputeFogFactor(o.positionCS.z));
                #if defined(_REFLECTIVE)
                o.normalWS = normal;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;

                #if defined(LIGHTMAP_ON)
                half3 light = SampleLightmap(i.lightmapUV, half3(0, 1, 0));
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                // Same sum as URP's subtractive mode.
                half lit = lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS)), half(1), GetMainLightShadowFade(i.positionWS));
                half3 shaded = max(light - i.sunAndFog.rgb * (1 - lit), _SubtractiveShadowColor.rgb);
                light = min(light, lerp(light, shaded, GetMainLightShadowStrength()));
                #endif
                #else
                half3 light = i.sh + i.sunAndFog.rgb;
                #endif

                #if defined(_REFLECTIVE)
                half3 normal = normalize(i.normalWS);
                half3 view = normalize(GetCameraPositionWS() - i.positionWS);
                half3 tint = lerp(half3(0.04, 0.04, 0.04), base, _Metallic);
                half rough = 1 - _Smoothness;
                half edge = Pow4(1 - saturate(dot(normal, view)));
                half grazing = saturate(_Smoothness + 1 - (1 - _Metallic) * 0.96);
                half3 mirror = GlossyEnvironmentReflection(reflect(-view, normal), rough, half(1), true);
                half3 color = base * light * ((1 - _Metallic) * 0.96) + mirror * lerp(tint, grazing.xxx, edge) / (1 + rough * rough * rough * rough);
                #else
                half3 color = base * light;
                #endif

                #if defined(_EMISSION)
                color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #endif
                return half4(MixFog(color, i.sunAndFog.w), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            float4 Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                float3 at = TransformObjectToWorld(positionOS.xyz);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(at, TransformObjectToWorldNormal(normalOS), _LightDirection)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        // Only used while baking light.
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                MetaInput m = (MetaInput)0;
                m.Albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                #if defined(_EMISSION)
                m.Emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #endif
                return UniversalFragmentMeta(i, m);
            }
            ENDHLSL
        }
    }
}

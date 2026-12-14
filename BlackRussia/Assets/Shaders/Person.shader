// Человек: кожа из текстуры, а майка, рукава, штаны и обувь красятся по маске в нужные цвета прямо в шейдере.
// Рельеф мышц (карта нормалей) гасится там, где надета ткань, а на ткани видна мелкая сетка плетения.
Shader "BlackRussia/Person"
{
    Properties
    {
        _BaseMap ("Кожа", 2D) = "white" {}
        [Normal] _BumpMap ("Нормали", 2D) = "bump" {}
        _SkinTint ("Оттенок кожи", Color) = (1,1,1,1)
        _ShirtColor ("Майка", Color) = (0.5,0.5,0.5,1)
        _PantsColor ("Штаны", Color) = (0.2,0.2,0.25,1)
        _ShoeColor ("Обувь", Color) = (0.12,0.1,0.09,1)
        _LongSleeve ("Длинный рукав", Range(0,1)) = 0
        _Cuts ("Крой: подол, ворот, обувь, короткий рукав", Vector) = (0.965, 1.516, 0.102, 0.37)
        _LongCut ("Конец длинного рукава", Float) = 0.66
        _Pattern ("Узор: 0 гладкая, 1 полоска, 2 куртка на молнии", Range(0,3)) = 0
        _PatternColor ("Цвет узора", Color) = (1,1,1,1)
        _ShirtLoose ("Свободная майка, м", Range(0,0.05)) = 0.022
        _PantsLoose ("Свободные штаны, м", Range(0,0.05)) = 0.015
        _ShirtFlare ("Подол майки шире, м", Range(0,0.06)) = 0.03
        _PantsFlare ("Штанины шире к низу, м", Range(0,0.05)) = 0.016
        _BumpScale ("Рельеф кожи", Range(0,1.5)) = 0.8
        _SkinSmooth ("Гладкость кожи", Range(0,1)) = 0.3
        _ClothSmooth ("Гладкость ткани", Range(0,1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _SkinTint;
            half4 _ShirtColor;
            half4 _PantsColor;
            half4 _ShoeColor;
            half _LongSleeve;
            float4 _Cuts;
            float _LongCut;
            half _Pattern;
            half4 _PatternColor;
            half _ShirtLoose;
            half _PantsLoose;
            half _ShirtFlare;
            half _PantsFlare;
            half _BumpScale;
            half _SkinSmooth;
            half _ClothSmooth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 bindPos : TEXCOORD1;   // положение в позе Т: по нему считается крой
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                float3 posOS : TEXCOORD5;
                float3 bindPos : TEXCOORD6;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                // Свободная одежда: майка и штаны чуть «надуваются» вдоль нормали сглаженной сетки.
                // Вес «надувания» хранится в цвете вершины сетки (R майка, G штаны, B расширение к подолу, A предплечья): одинаков на швах UV.
                half4 mv = i.color;
                float infl = (mv.r + mv.a * _LongSleeve) * (_ShirtLoose + _ShirtFlare * mv.b)
                    + mv.g * (_PantsLoose + _PantsFlare * mv.b);
                float3 posOS = i.positionOS.xyz + i.normalOS * infl;
                o.posOS = posOS;
                o.bindPos = i.bindPos;
                VertexPositionInputs p = GetVertexPositionInputs(posOS);
                VertexNormalInputs n = GetVertexNormalInputs(i.normalOS, i.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.normalWS = n.normalWS;
                real sign = i.tangentOS.w * GetOddNegativeScale();
                o.tangentWS = half4(n.tangentWS, sign);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            // Край ткани: d — расстояние до линии кроя в метрах; ширина сглаживания в один пиксель даёт ровную линию.
            half Edge(float d)
            {
                float w = fwidth(d) * 0.8 + 0.0003;
                return smoothstep(-w, w, d);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 skin = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                // Крой по положению точки в позе Т: майка ниже воротника и выше подола до конца рукава, штаны — между подолом и обувью.
                float3 b = i.bindPos;
                float ax = abs(b.x);
                float collar = _Cuts.y + 0.6 * max(0.0, ax - 0.07);
                float sleeveEnd = lerp(_Cuts.w, _LongCut, _LongSleeve);
                float dShirt = min(b.y - _Cuts.x, min(collar - b.y, sleeveEnd - ax));
                float dPants = min(_Cuts.x - b.y, b.y - _Cuts.z);
                float dShoe = _Cuts.z - b.y;
                half shirt = Edge(dShirt);
                half pants = Edge(dPants);
                half shoe = Edge(dShoe);
                half cloth = saturate(shirt + pants + shoe);
                // Шов по краю ткани: тёмная полоска шириной около 5 мм у ворота, рукавов, подола и штанин.
                half seam = 1.0 - smoothstep(0.0, 0.005, min(abs(dShirt), min(abs(dPants), abs(dShoe))));
                // Ткань: сетка плетения даёт ±6 % яркости.
                half weave = 0.94 + 0.06 * Hash(floor(i.uv * 520.0));
                half3 albedo = skin.rgb * _SkinTint.rgb;
                half3 top = _ShirtColor.rgb * weave;
                // Узоры на майке: полоска (по высоте тела) и куртка с молнией по центру груди.
                if (_Pattern > 0.5 && _Pattern < 1.5)
                    top = lerp(top, _PatternColor.rgb * weave, step(0.5, frac(i.posOS.y * 8.0)));
                if (_Pattern > 1.5)
                    top = lerp(top, _PatternColor.rgb * weave, saturate(1.0 - abs(i.posOS.x) * 90.0) * step(0.0, i.posOS.z));
                albedo = lerp(albedo, top, shirt);
                albedo = lerp(albedo, _PantsColor.rgb * weave, pants);
                albedo = lerp(albedo, _ShoeColor.rgb, shoe);
                albedo *= 1.0 - 0.16 * seam * cloth;

                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                nTS = lerp(nTS, half3(0, 0, 1), cloth * 0.9);
                nTS = normalize(nTS);
                half3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                half3 normalWS = normalize(TransformTangentToWorld(nTS, half3x3(i.tangentWS.xyz, bitangent, i.normalWS)));

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                s.specular = 0;
                s.smoothness = lerp(_SkinSmooth, _ClothSmooth, cloth);
                s.occlusion = 1;
                s.alpha = 1;
                s.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, s);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - positionWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}

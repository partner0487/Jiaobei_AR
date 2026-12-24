// 只畫影子的地板：沒有影子的地方完全透明，看到的就是相機畫面。
// 不寫深度，所以不會遮住筊杯。
Shader "Jiaobei/Shadow Only"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.35, 0.36, 0.4, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-1" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero, Zero One
            Cull Back
            ZTest LEqual
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0; // 必須是 float：half 在手機上會讓影子變成鋸齒
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                VertexPositionInputs p = (VertexPositionInputs)0;
                p.positionWS = input.positionWS;
                p.positionCS = input.positionCS;
                half lit = MainLightRealtimeShadow(GetShadowCoord(p));
                lit = lerp(lit, 1, GetMainLightShadowFade(input.positionWS)); // 影子距離邊界淡出
                half3 color = lerp(half3(1, 1, 1), _ShadowColor.rgb, (1 - lit) * _ShadowColor.a);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}

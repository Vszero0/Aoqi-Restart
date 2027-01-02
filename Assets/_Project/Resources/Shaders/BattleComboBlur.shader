Shader "Aoqi/BattleComboBlur"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _ComboBlur ("UV limits, local and UV radius", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _ComboBlur;
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float side = uv.x < dot(_ComboBlur.xy, float2(.5,.5)) ? -1 : 1;
                positionOS.x += side * _ComboBlur.z;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv + float2(side * _ComboBlur.w, 0);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 sum = 0;
                // Sample transparent black outside the glyph, never the next atlas entry.
                [unroll] for (int k = -10; k <= 10; k++)
                {
                    float2 uv = i.uv + float2(_ComboBlur.w * (k * .1), 0);
                    half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    c.rgb *= c.a;
                    sum += c * (step(_ComboBlur.x, uv.x) * step(uv.x, _ComboBlur.y));
                }
                return sum / 21;
            }
            ENDHLSL
        }
    }
}

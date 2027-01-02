Shader "Aoqi/UIHolographicFoil"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RarityColorA ("Rarity Color A", Color) = (0.16, 0.28, 0.58, 1)
        _RarityColorB ("Rarity Color B", Color) = (0.98, 0.80, 0.26, 1)
        _Tilt ("Card Tilt XY", Vector) = (0, 0, 0, 0)
        _HoloIntensity ("Holo Intensity", Range(0, 1.5)) = 0.85
        _TimeSec ("Time", Float) = 0
        _CornerRadius ("Corner Radius", Range(0, 0.25)) = 0.055
        _BorderWidth ("Border Width", Range(0.005, 0.08)) = 0.022
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 uv            : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _RarityColorA;
            fixed4 _RarityColorB;
            float4 _Tilt;
            float _HoloIntensity;
            float _TimeSec;
            float _CornerRadius;
            float _BorderWidth;
            float4 _ClipRect;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            float roundedBoxSdf(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed3 holoSpectrum(float t)
            {
                return 0.56 + 0.44 * cos(6.28318 * (t + float3(0.0, 0.33, 0.67)));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float2 p = uv - 0.5;
                float sdf = roundedBoxSdf(p, float2(0.49, 0.49), _CornerRadius);
                float mask = 1.0 - smoothstep(-0.004, 0.004, sdf);
                if (mask <= 0.001) discard;

                // Luxury vertical + radial cosmic gradient base
                float rad = length(p * float2(1.1, 0.85));
                fixed3 baseCol = lerp(_RarityColorA.rgb * 1.15, _RarityColorA.rgb * 0.42, saturate(rad * 1.35));
                baseCol += _RarityColorB.rgb * (0.28 * exp(-rad * 2.4));

                // Subtle diamond-weave luxury guilloche pattern
                float2 weaveUv = p * 26.0;
                float weave = sin(weaveUv.x + weaveUv.y) * sin(weaveUv.x - weaveUv.y);
                baseCol += _RarityColorB.rgb * (0.045 * smoothstep(0.35, 0.95, abs(weave)));

                // Iridescent holographic diffraction bands reacting to mouse tilt + time
                float tiltShift = dot(p, _Tilt.xy * 1.85) + _Tilt.x * 0.45 - _Tilt.y * 0.35;
                float diag = uv.x * 1.35 + uv.y * 0.95;
                float phase = diag * 1.8 + tiltShift * 2.2 + _TimeSec * 0.22;
                fixed3 rainbow = holoSpectrum(phase);
                float bandMask = 0.5 + 0.5 * sin(diag * 11.0 + tiltShift * 14.0 - _TimeSec * 1.4);
                baseCol += rainbow * (0.28 * _HoloIntensity * (0.35 + 0.65 * bandMask));

                // Specular diagonal glass sweep synced with mouse tilt & periodic glint
                float sweepPos = frac(_TimeSec * 0.24) * 2.4 - 0.7;
                float sheen1 = exp(-pow((uv.x * 0.8 + uv.y * 0.6 - 0.7 - _Tilt.x * 0.35 - _Tilt.y * 0.25), 2.0) * 18.0);
                float sheen2 = exp(-pow((uv.x * 0.9 + uv.y * 0.5 - sweepPos), 2.0) * 42.0);
                baseCol += (fixed3(1.0, 0.98, 0.92) * sheen1 * 0.28 + lerp(fixed3(1,1,1), rainbow, 0.45) * sheen2 * 0.48) * saturate(_HoloIntensity + 0.25);

                // Twinkling holographic starlight micro-glitter
                float2 grid = floor(uv * float2(34.0, 48.0));
                float rnd = hash21(grid);
                if (rnd > 0.945)
                {
                    float2 f = frac(uv * float2(34.0, 48.0)) - 0.5;
                    float star = exp(-dot(f, f) * 36.0);
                    float twinkle = 0.5 + 0.5 * sin(_TimeSec * (3.5 + rnd * 6.0) + rnd * 40.0 + _Tilt.x * 10.0);
                    baseCol += lerp(fixed3(1, 0.98, 0.88), rainbow, 0.55) * (star * twinkle * 1.15 * _HoloIntensity);
                }

                // Molten gilded + inner hairline bevel frame
                float outerBorder = 1.0 - smoothstep(0.0, _BorderWidth, abs(sdf + _BorderWidth * 0.5));
                float innerLine = 1.0 - smoothstep(0.0, 0.005, abs(sdf + _BorderWidth * 1.45));
                float rimAngle = atan2(p.y, p.x);
                float rimFlow = 0.65 + 0.35 * sin(rimAngle * 3.0 - _TimeSec * 2.6 + _Tilt.x * 4.0);
                fixed3 borderCol = lerp(_RarityColorB.rgb, fixed3(1.0, 0.98, 0.86), rimFlow * 0.55) + rainbow * (0.22 * _HoloIntensity);
                baseCol = lerp(baseCol, borderCol * 1.12, saturate(outerBorder * 0.95));
                baseCol += borderCol * (innerLine * 0.55);

                fixed4 col = fixed4(baseCol, mask * i.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                    col.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                return col;
            }
            ENDCG
        }
    }
}

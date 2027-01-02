Shader "Aoqi/UIRadiantBurst"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _CoreColor ("Core Color", Color) = (1.0, 0.95, 0.78, 1)
        _RayColor ("Ray Color", Color) = (0.35, 0.72, 1.0, 1)
        _AccentColor ("Accent Color", Color) = (1.0, 0.78, 0.22, 1)
        _TimeSec ("Time", Float) = 0
        _Intensity ("Intensity", Range(0, 2.5)) = 1.0
        _Burst ("Shockwave Progress", Range(0, 1.5)) = 0
        _RayDensity ("Ray Density", Float) = 14.0
        _HaloScale ("Halo Scale", Range(0.2, 2.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color  : COLOR;
                float2 uv     : TEXCOORD0;
            };

            fixed4 _Color;
            fixed4 _CoreColor;
            fixed4 _RayColor;
            fixed4 _AccentColor;
            float _TimeSec;
            float _Intensity;
            float _Burst;
            float _RayDensity;
            float _HaloScale;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Aspect-friendly centered coordinates in [-1, 1]
                float2 p = (i.uv - 0.5) * 2.0;
                float r = length(p);
                float ang = atan2(p.y, p.x);

                // 1. Dual counter-rotating volumetric God Rays
                float raysA = pow(0.5 + 0.5 * sin(ang * _RayDensity + _TimeSec * 0.9), 3.0);
                float raysB = pow(0.5 + 0.5 * sin(ang * (_RayDensity * 0.65) - _TimeSec * 0.55 + 1.2), 4.0);
                float rayFalloff = exp(-r * 1.45) * smoothstep(1.25, 0.12, r);
                fixed3 rayCol = (_RayColor.rgb * raysA * 0.68 + _AccentColor.rgb * raysB * 0.58) * rayFalloff;

                // 2. Sacred astrolabe concentric rings with orbiting star beads
                float rScaled = r / max(0.2, _HaloScale);
                float ring1 = exp(-pow((rScaled - 0.42) * 32.0, 2.0)) * (0.55 + 0.45 * sin(ang * 6.0 + _TimeSec * 2.4));
                float ring2 = exp(-pow((rScaled - 0.58) * 28.0, 2.0)) * (0.50 + 0.50 * sin(ang * 8.0 - _TimeSec * 1.9));
                float beads = exp(-pow((rScaled - 0.42) * 24.0, 2.0)) * pow(0.5 + 0.5 * sin(ang * 12.0 + _TimeSec * 2.4), 16.0);
                fixed3 ringCol = lerp(_RayColor.rgb, _AccentColor.rgb, 0.55) * (ring1 * 0.72 + ring2 * 0.48) + _CoreColor.rgb * beads * 1.3;

                // 3. Soft incandescent core bloom + 4-point diamond star flare
                float core = exp(-r * r * 6.8);
                float crossX = exp(-abs(p.y) * 24.0) * exp(-abs(p.x) * 2.2);
                float crossY = exp(-abs(p.x) * 24.0) * exp(-abs(p.y) * 2.2);
                fixed3 coreCol = _CoreColor.rgb * (core * 0.95 + (crossX + crossY) * 0.42);

                // 4. Expanding chromatic shockwave ring triggered at box break (_Burst 0..1)
                fixed3 burstCol = 0;
                if (_Burst > 0.001 && _Burst < 1.25)
                {
                    float bRad = _Burst * 1.05;
                    float wave = exp(-pow((r - bRad) * 18.0, 2.0)) * saturate(1.15 - _Burst);
                    float innerFlash = exp(-r * r * 3.5) * saturate(1.0 - _Burst * 1.6);
                    burstCol = lerp(_AccentColor.rgb, _CoreColor.rgb, 0.6) * wave * 2.1 + _CoreColor.rgb * innerFlash * 1.4;
                }

                fixed3 finalRgb = (rayCol + ringCol + coreCol + burstCol) * _Intensity * i.color.rgb;
                float alpha = saturate(max(max(finalRgb.r, finalRgb.g), finalRgb.b)) * i.color.a;
                return fixed4(finalRgb, alpha);
            }
            ENDCG
        }
    }
}

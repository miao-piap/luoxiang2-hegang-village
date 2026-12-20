Shader "Luo/Toon"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _ShadowColor ("Shadow Tint", Color) = (0.45,0.52,0.72,1)
        _RimColor ("Rim Color", Color) = (1,0.85,0.6,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 3
        _RimStrength ("Rim Strength", Range(0,1)) = 0.35
        _OutlineColor ("Outline Color", Color) = (0.08,0.07,0.12,1)
        _OutlineWidth ("Outline Width", Range(0,0.05)) = 0.012
        _Emission ("Emission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        // Inverted-hull outline: clean ink edge like anime illustration
        Pass
        {
            Name "OUTLINE"
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _OutlineWidth;
            fixed4 _OutlineColor;
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert(appdata_base v)
            {
                v2f o;
                float3 p = v.vertex.xyz + v.normal * _OutlineWidth;
                o.pos = UnityObjectToClipPos(float4(p, 1));
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return _OutlineColor; }
            ENDCG
        }

        CGPROGRAM
        #pragma surface surf ToonRamp addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        fixed4 _ShadowColor;
        fixed4 _RimColor;
        float _RimPower;
        float _RimStrength;
        fixed4 _Emission;

        struct Input { float2 uv_MainTex; float3 viewDir; };

        // 3-band cel ramp: shadow / mid / lit, warm key + cool shadow
        half4 LightingToonRamp(SurfaceOutput s, half3 lightDir, half atten)
        {
            half ndl = dot(s.Normal, lightDir) * 0.5 + 0.5;
            half band = ndl < 0.38 ? 0.42 : (ndl < 0.68 ? 0.78 : 1.08);
            half3 shadowMix = lerp(_ShadowColor.rgb, half3(1,1,1), band);
            half4 c;
            c.rgb = s.Albedo * _LightColor0.rgb * shadowMix * atten;
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = tex.rgb * _Color.rgb;
            o.Alpha = tex.a * _Color.a;
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = _Emission.rgb + _RimColor.rgb * pow(rim, _RimPower) * _RimStrength;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

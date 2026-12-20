Shader "Game/Toon/Anime"
{
    // Built-in Render Pipeline toon shader (project has no URP package).
    // Cel bands via smoothstep + fresnel rim + inverted-hull outline.
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _ShadowThreshold ("Shadow Threshold", Range(0,1)) = 0.32
        _ShadowColor ("Shadow Color", Color) = (0.42,0.40,0.52,1)
        _RimThreshold ("Rim Threshold", Range(0,1)) = 0.62
        _RimColor ("Rim Color", Color) = (1.0,0.72,0.45,1)
        _OutlineWidth ("Outline Width", Range(0,0.02)) = 0.004
        _OutlineColor ("Outline Color", Color) = (0.10,0.08,0.10,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        // Outline pass (inverted hull)
        Pass
        {
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _OutlineWidth; fixed4 _OutlineColor;
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert(appdata_base v)
            {
                v2f o;
                float3 p = v.vertex.xyz + v.normal * _OutlineWidth;
                o.pos = UnityObjectToClipPos(float4(p,1));
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return _OutlineColor; }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex; float4 _MainTex_ST;
            fixed4 _Color; fixed4 _ShadowColor; fixed4 _RimColor;
            float _ShadowThreshold; float _RimThreshold;
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                SHADOW_COORDS(3)
            };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                o.viewDirWS = WorldSpaceViewDir(v.vertex);
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv) * _Color;
                float3 N = normalize(i.normalWS);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(i.viewDirWS);
                half NdotL = saturate(dot(N, L));
                half toon = smoothstep(_ShadowThreshold - 0.02, _ShadowThreshold + 0.02, NdotL);
                half toon2 = smoothstep(0.66, 0.70, NdotL);
                half3 diffuse = lerp(_ShadowColor.rgb * col.rgb, col.rgb * 0.92, toon);
                diffuse = lerp(diffuse, col.rgb * 1.08, toon2);
                half rim = 1.0 - saturate(dot(N, V));
                rim = smoothstep(_RimThreshold - 0.08, _RimThreshold + 0.08, rim);
                diffuse += _RimColor.rgb * rim * 0.35;
                diffuse *= _LightColor0.rgb;
                diffuse += col.rgb * UNITY_LIGHTMODEL_AMBIENT.rgb;
                UNITY_LIGHT_ATTENUATION(atten, i, i.pos);
                return fixed4(diffuse * atten, col.a);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vert(appdata_base v) { v2f o; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o); return o; }
            float4 frag(v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i); }
            ENDCG
        }
    }
    FallBack "Diffuse"
}

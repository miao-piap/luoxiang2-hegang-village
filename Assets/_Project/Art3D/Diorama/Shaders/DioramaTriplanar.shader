Shader "Luo2/DioramaTriplanar"
{
    // World-space triplanar detail for modeled 2.5D scenery.
    // Combined meshes carry no usable world UVs (one cube UV per
    // object, huge walls next to tiny props), so detail textures
    // are projected from world position: brick courses / roof
    // tiles / slabs keep one consistent real-world scale across
    // street and village, and seams never stretch.
    Properties
    {
        _Color ("Base Color", Color) = (1,1,1,1)
        _MainTex ("Detail (luminance)", 2D) = "white" {}
        _TexScale ("Tiles per world unit", Float) = 0.5
        _DetailStrength ("Detail Strength", Range(0,1)) = 0.85
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.08
        _EmissionColor ("Emission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        float _TexScale;
        float _DetailStrength;
        half _Metallic;
        half _Glossiness;
        fixed4 _EmissionColor;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = abs(normalize(IN.worldNormal));
            n = pow(n, 4.0);
            n /= (n.x + n.y + n.z);
            float3 p = IN.worldPos * _TexScale;
            half dx = tex2D(_MainTex, p.zy).r;
            half dy = tex2D(_MainTex, p.xz).r;
            half dz = tex2D(_MainTex, p.xy).r;
            half detail = dx * n.x + dy * n.y + dz * n.z;
            // textures average ~0.82; renormalise so the graded
            // palette colour is preserved, detail only modulates
            half mul = lerp(1.0, detail / 0.82, _DetailStrength);
            o.Albedo = _Color.rgb * mul;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Emission = _EmissionColor.rgb;
            o.Alpha = _Color.a;
        }
        ENDCG
    }
    FallBack "Standard"
}

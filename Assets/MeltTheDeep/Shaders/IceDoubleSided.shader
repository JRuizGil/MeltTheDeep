// Standard lighting without back-face culling.
// Marching cubes leaves a few triangles wound inwards in ambiguous cubes; culled, they show as slits
// you can see through from some angles. Vertex normals come from the density gradient, so lighting
// stays correct on either side.
Shader "MeltTheDeep/IceDoubleSided"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0.6, 0.64, 1)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.62
        _Metallic ("Metallic", Range(0, 1)) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        fixed4 _Color;
        half _Glossiness;
        half _Metallic;

        struct Input { float3 worldPos; };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            o.Albedo = _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

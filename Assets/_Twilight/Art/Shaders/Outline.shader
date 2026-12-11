// 第四十二轮（PICO：贴合系统眼手范式）：被看着的按钮 / 圆钮外缘描一圈实体边（外壳法：只画背面、沿法线往外推一点）。
// 不发光、不透明（透视画面里也稳），颜色取八音盒金边同色系；宽度按世界米数，和物体缩放无关。
Shader "Twilight/Outline"
{
    Properties
    {
        _Color ("描边颜色", Color) = (0.8, 0.62, 0.34, 1)
        _Width ("宽度（米）", Float) = 0.001
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+20" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Width;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A a)
            {
                V v; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(v);
                float3 wp = TransformObjectToWorld(a.pos.xyz);
                float3 wn = normalize(TransformObjectToWorldNormal(a.n));
                v.pos = TransformWorldToHClip(wp + wn * _Width);
                return v;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(_Color.rgb, 1);
            }
            ENDHLSL
        }
    }
}

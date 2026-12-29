// Compile with fxc /T ps_2_0 /E main /Fo LyricEdge.ps LyricEdge.hlsl
sampler2D glyph : register(s0);
float4 delta : register(c0);
float ink : register(c1);
float halo : register(c2);
float shade : register(c3);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 src = tex2D(glyph,uv);
    float2 x=delta.xy, y=delta.zw;
    float4 axes=tex2D(glyph,uv+x)+tex2D(glyph,uv-x)
               +tex2D(glyph,uv+y)+tex2D(glyph,uv-y);
    float4 corners=tex2D(glyph,uv+x+y)+tex2D(glyph,uv-x-y)
                  +tex2D(glyph,uv+x-y)+tex2D(glyph,uv-x+y);
    float4 outer=tex2D(glyph,uv+x*2)+tex2D(glyph,uv-x*2)
                +tex2D(glyph,uv+y*2)+tex2D(glyph,uv-y*2);
    // Infer local ink from premultiplied strokes, even on transparent edge pixels.
    float4 nearInk=axes*2+corners+outer*.35+src;
    float light=step(.51*nearInk.a,dot(nearInk.rgb,float3(.213,.715,.072)));
    float3 rim=lerp(float3(.98,.99,1),float3(.025,.048,.085),light);
    float edge=saturate((axes.a*2+corners.a)/6)*ink;
    float soft=(axes.a+corners.a+outer.a)*(halo/12);
    float shadow=(corners.a+outer.a)*(shade/8);
    float alpha=saturate(edge+(1-edge)*(soft+shadow))*(1-src.a);
    return src+float4(rim,1)*alpha;
}

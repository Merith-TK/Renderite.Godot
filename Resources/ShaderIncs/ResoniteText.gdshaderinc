// Shared glyph rendering of unity's Text/Unlit (TextUnlit) and UI/TextUnlit (UI_TextUnlit).
// Keywords: RASTER, SDF or MSDF (atlas type), OUTLINE.
// The per glyph face dilate and outline size come from the mesh normal (x, y), see UnityRawNormal.
//
// Usage: TextVertex in vertex(), then in fragment(): vec4 c = TextColor(UV, COLOR, clipValue); clip(clipValue);
#ifndef RESONITE_TEXT
#define RESONITE_TEXT

MapTexture2DOne(FontAtlas)

uniform vec4 _TintColor : source_color = vec4(1.0);
uniform vec4 _OutlineColor : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _BackgroundColor : source_color = vec4(0.0);
uniform vec4 _Range = vec4(0.001, 0.001, 0.0, 0.0);
uniform float _FaceDilate = 0.0;
uniform float _FaceSoftness = 0.0;
uniform float _OutlineSize = 0.0;

// (face dilate, outline size) of the glyph
varying vec2 textExtraData;

#define TextVertex textExtraData = UnityRawNormal.xy;

// clipValue < 0 means the fragment should be discarded (unity's clip)
vec4 TextColor(vec2 uv, vec4 vertexColor, out float clipValue)
{
    vec4 atlasColor = SampleTexture(FontAtlas, uv);
    vec4 c = vec4(1.0);
    clipValue = 1.0;

#if defined(MSDF) || defined(SDF)
    vec2 msdfUnit = _Range.xy;

#ifdef MSDF
    float sigDist = median(atlasColor.r, atlasColor.g, atlasColor.b) - 0.5;
#else
    float sigDist = atlasColor.a - 0.5;
#endif

    sigDist += _FaceDilate + textExtraData.x;

    float antiAliasing = dot(msdfUnit, 0.5 / fwidth(uv));
    antiAliasing = max(antiAliasing, 1.0);

    float glyphLerp = mix(sigDist * antiAliasing, sigDist, _FaceSoftness);
    glyphLerp = saturate(glyphLerp + 0.5);

    clipValue = max(glyphLerp, _BackgroundColor.a) - 0.001;

    vec4 fillColor = _TintColor * vertexColor;

#ifdef OUTLINE
    float outlineDist = sigDist - (_OutlineSize + textExtraData.y);
    float outlineLerp = mix(outlineDist * antiAliasing, outlineDist, _FaceSoftness);
    outlineLerp = saturate(outlineLerp + 0.5);

    fillColor = mix(_OutlineColor * vec4(1.0, 1.0, 1.0, vertexColor.a), fillColor, outlineLerp);
#endif

    c = mix(_BackgroundColor * vertexColor, fillColor, glyphLerp);
#endif

#ifdef RASTER
    c = atlasColor * vertexColor;
    clipValue = c.a - 0.001;
#endif

    return c;
}

#endif

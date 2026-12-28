using System;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace Renderite.Godot.Source;

/// <summary>
/// Makes any ported shader work with particles. Unity's particle system computes the vertices itself, here ResoniteParticlesVertex does it at the start
/// of vertex(). Built-ins only exist in vertex() itself, so its code has to be inserted there
/// </summary>
public static partial class ParticleShader
{
    private const string Functions = "#include \"res://Resources/ShaderIncs/ResoniteParticles.gdshaderinc\"\n";
    private const string Vertex = "#include \"res://Resources/ShaderIncs/ResoniteParticlesVertex.gdshaderinc\"\n";

    [GeneratedRegex(@"^[ \t]*#include[ \t]+""([^""]+)""[^\n]*$", RegexOptions.Multiline)]
    private static partial Regex IncludeRegex();
    [GeneratedRegex(@"^[ \t]*void\s+vertex\s*\(\s*\)\s*\{", RegexOptions.Multiline)]
    private static partial Regex VertexRegex();

    public static string Convert(string code)
    {
        code = Expand(code, "res://Resources/Shaders");
        return VertexRegex().IsMatch(code)
            ? VertexRegex().Replace(code, _ => $"{Functions}void vertex()\n{{\n{Vertex}")
            : new StringBuilder(code).Append('\n').Append(Functions).Append("void vertex()\n{\n").Append(Vertex).Append("}\n").ToString();
    }

    /// <summary>
    /// Replaces includes that contain vertex() with their code
    /// </summary>
    private static string Expand(string code, string folder) => IncludeRegex().Replace(code, match =>
    {
        var path = match.Groups[1].Value;
        if (!path.Contains("://", StringComparison.Ordinal)) path = $"{folder}/{path}";
        if (!ResourceLoader.Exists(path)) return match.Value;
        var included = Expand(ResourceLoader.Load<ShaderInclude>(path).Code, path[..path.LastIndexOf('/')]);
        return VertexRegex().IsMatch(included) ? included + "\n" : $"#include \"{path}\"";
    });
}

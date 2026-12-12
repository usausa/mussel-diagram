namespace MusselDiagram;

using System.Reflection;
using System.Text.RegularExpressions;

using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class ScriptBridgeTests
{
    [Fact]
    public void ScriptEntryPointsStayOutOfThePublicApi()
    {
        var entryPoints = typeof(MusselDiagramView).Assembly.GetExportedTypes()
            .SelectMany(static x => x.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(static x => x.IsDefined(typeof(JSInvokableAttribute), false))
            .Select(static x => $"{x.DeclaringType!.Name}.{x.Name}");

        Assert.Empty(entryPoints);
    }

    [Fact]
    public void EveryCallFromTheScriptHasAnEntryPoint()
    {
        var script = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.js"));
        var names = Calls().Matches(script).Select(static x => x.Groups["name"].Value).Distinct().ToList();
        var entryPoints = typeof(DiagramScriptBridge).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(static x => x.IsDefined(typeof(JSInvokableAttribute), false))
            .Select(static x => x.Name)
            .ToList();

        Assert.NotEmpty(names);
        Assert.All(names, name => Assert.Contains(name, entryPoints));
    }

    [Fact]
    public void EveryCallFromTheScriptPassesAsManyArgumentsAsItsEntryPointTakes()
    {
        var script = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.js"));
        var counts = typeof(DiagramScriptBridge).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(static x => x.IsDefined(typeof(JSInvokableAttribute), false))
            .ToDictionary(static x => x.Name, static x => x.GetParameters().Length, StringComparer.Ordinal);
        var calls = Calls().Matches(script).Select(x => (Name: x.Groups["name"].Value, Count: ArgumentCount(script, x.Index + x.Length))).ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.Equal((call.Name, counts[call.Name]), (call.Name, call.Count)));
    }

    private static int ArgumentCount(string script, int start)
    {
        var depth = 0;
        var count = 0;
        char? quote = null;
        for (var i = start; i < script.Length; i++)
        {
            var c = script[i];
            if (quote is { } open)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == open)
                {
                    quote = null;
                }

                continue;
            }

            switch (c)
            {
                case '\'' or '"' or '`':
                    quote = c;
                    break;
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}' when depth == 0:
                    return count;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    count++;
                    break;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"invokeMethodAsync\(\s*'(?<name>\w+)'")]
    private static partial Regex Calls();
}

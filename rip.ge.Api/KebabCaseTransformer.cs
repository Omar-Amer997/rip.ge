using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;

namespace rip.ge.Api;

public partial class KebabCaseParameterTransformer : IOutboundParameterTransformer
{
    public string? TransformOutbound(object? value)
    {
        if (value == null)
        {
            return null;
        }

        var stringValue = value.ToString();
        return stringValue == null ? null : MyRegex().Replace(stringValue, "$1-$2").ToLower();
    }

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex MyRegex();
}


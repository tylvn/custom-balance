using System;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Models;

namespace CustomBalance.Reverts;

/// <summary>Reflective model-type lookup that survives namespace moves in game updates.</summary>
internal static class TypeLookup
{
    public static Type? Find<TBase>(string fullName, string simpleName) where TBase : class
    {
        Assembly assembly = typeof(TBase).Assembly;
        Type? direct = assembly.GetType(fullName, throwOnError: false);
        if (direct != null && typeof(TBase).IsAssignableFrom(direct))
        {
            return direct;
        }

        try
        {
            foreach (Type candidate in assembly.GetTypes())
            {
                if (candidate.Name == simpleName && typeof(TBase).IsAssignableFrom(candidate))
                {
                    return candidate;
                }
            }
        }
        catch (ReflectionTypeLoadException ex)
        {
            foreach (Type? candidate in ex.Types)
            {
                if (candidate != null && candidate.Name == simpleName && typeof(TBase).IsAssignableFrom(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public static MethodInfo RequireGetter(Type type, string propertyName)
    {
        return type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?.GetGetMethod(nonPublic: true)
            ?? throw new MissingMethodException(type.Name + "." + propertyName + " getter was not found");
    }

    public static MethodInfo RequireMethod(Type type, string methodName)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                                   BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        MethodInfo[] matches = type.GetMethods(flags).Where(m => m.Name == methodName).ToArray();
        if (matches.Length == 1)
        {
            return matches[0];
        }
        MethodInfo? parameterless = matches.FirstOrDefault(m => m.GetParameters().Length == 0);
        if (parameterless != null)
        {
            return parameterless;
        }
        throw new MissingMethodException(type.Name + "." + methodName + " was not found (or is ambiguous)");
    }
}

using System.Reflection;
using Xunit;

var testAssembly = typeof(PulseDL.Tests.PlatformDetectorTests).Assembly;
var testClasses = testAssembly.GetTypes()
    .Where(t => t.IsClass && !t.IsAbstract && t.IsPublic)
    .OrderBy(t => t.Name)
    .ToList();

var passed = 0;
var failed = 0;

foreach (var type in testClasses)
{
    var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Where(m => m.GetCustomAttribute<FactAttribute>() is not null ||
                    m.GetCustomAttribute<TheoryAttribute>() is not null)
        .OrderBy(m => m.Name)
        .ToList();

    foreach (var method in methods)
    {
        var inlineCases = method.GetCustomAttributes<InlineDataAttribute>()
            .Select(attr => attr.GetData(method).First())
            .ToList();

        var cases = method.GetCustomAttribute<TheoryAttribute>() is not null
            ? inlineCases
            : [Array.Empty<object?>()];

        for (var idx = 0; idx < cases.Count; idx++)
        {
            var testArgs = cases[idx];
            var label = cases.Count > 1
                ? $"{type.Name}.{method.Name}({string.Join(", ", testArgs.Select(a => a?.ToString() ?? "null"))})"
                : $"{type.Name}.{method.Name}";

            object? instance = null;
            try
            {
                instance = Activator.CreateInstance(type);
                var result = method.Invoke(instance, testArgs);
                if (result is Task task)
                {
                    await task;
                }
                passed++;
                Console.WriteLine($"[PASS] {label}");
            }
            catch (TargetInvocationException tie)
            {
                failed++;
                Console.Error.WriteLine($"[FAIL] {label}: {tie.InnerException?.Message ?? tie.Message}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.Error.WriteLine($"[FAIL] {label}: {ex.Message}");
            }
            finally
            {
                if (instance is IDisposable disp)
                {
                    disp.Dispose();
                }
            }
        }
    }
}

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

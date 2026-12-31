using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

public static class MonoRunner {
    public static int Main(string[] args) {
        string dir = args[0];
        var asm = Assembly.LoadFrom(Path.Combine(dir, "Aoqi.Tests.EditMode.dll"));
        int passed = 0, failed = 0;
        foreach (var type in asm.GetTypes().Where(t => t.GetCustomAttribute<TestFixtureAttribute>() != null).OrderBy(t => t.Name)) {
            int tp = 0, tf = 0;
            var inst = Activator.CreateInstance(type);
            var oneTime = type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<OneTimeSetUpAttribute>() != null);
            oneTime?.Invoke(inst, null);
            var setup = type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
            foreach (var m in type.GetMethods()) {
                var cases = m.GetCustomAttributes<TestCaseAttribute>().ToArray();
                if (cases.Length > 0) {
                    foreach (var tc in cases) {
                        try {
                            setup?.Invoke(inst, null);
                            m.Invoke(inst, tc.Arguments);
                            passed++; tp++;
                        } catch (Exception ex) {
                            failed++; tf++;
                            Console.WriteLine($"FAIL {type.Name}.{m.Name}({string.Join(",", tc.Arguments)}): {ex.InnerException?.Message ?? ex.Message}");
                        }
                    }
                } else if (m.GetCustomAttribute<TestAttribute>() != null) {
                    try {
                        setup?.Invoke(inst, null);
                        m.Invoke(inst, null);
                        passed++; tp++;
                    } catch (Exception ex) {
                        failed++; tf++;
                        Console.WriteLine($"FAIL {type.Name}.{m.Name}: {ex.InnerException?.Message ?? ex.Message}");
                    }
                }
            }
            Console.WriteLine($"  {type.Name}: passed={tp}, failed={tf}");
        }
        Console.WriteLine($"TOTAL: passed={passed}, failed={failed}");
        return failed == 0 ? 0 : 1;
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace BuyucuAvi.Tests.Runner
{
    internal static class Program
    {
        private static int Main()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            Type[] fixtureTypes = assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && t.GetCustomAttribute<TestFixtureAttribute>() != null)
                .OrderBy(t => t.Name, StringComparer.Ordinal)
                .ToArray();

            int passed = 0;
            int failed = 0;
            List<string> failures = new List<string>();
            Stopwatch totalSw = Stopwatch.StartNew();

            Console.WriteLine("=================================================================");
            Console.WriteLine(" buyucuAvi — Birim Test Paketi (Unit Test Suite)");
            Console.WriteLine("=================================================================");

            foreach (Type fixtureType in fixtureTypes)
            {
                MethodInfo[] testMethods = fixtureType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                    .OrderBy(m => m.Name, StringComparer.Ordinal)
                    .ToArray();

                Console.WriteLine();
                Console.WriteLine($"[{fixtureType.Name}] ({testMethods.Length} test)");

                foreach (MethodInfo method in testMethods)
                {
                    Stopwatch testSw = Stopwatch.StartNew();
                    try
                    {
                        object instance = Activator.CreateInstance(fixtureType);
                        method.Invoke(instance, null);
                        testSw.Stop();
                        passed++;
                        Console.WriteLine($"  [PASS] {method.Name} ({testSw.ElapsedMilliseconds} ms)");
                    }
                    catch (TargetInvocationException tie)
                    {
                        testSw.Stop();
                        failed++;
                        Exception inner = tie.InnerException ?? tie;
                        string line = $"{fixtureType.Name}.{method.Name}: {inner.Message}";
                        failures.Add(line);
                        Console.WriteLine($"  [FAIL] {method.Name} ({testSw.ElapsedMilliseconds} ms) -> {inner.Message}");
                    }
                    catch (Exception ex)
                    {
                        testSw.Stop();
                        failed++;
                        string line = $"{fixtureType.Name}.{method.Name}: {ex.Message}";
                        failures.Add(line);
                        Console.WriteLine($"  [FAIL] {method.Name} ({testSw.ElapsedMilliseconds} ms) -> {ex.Message}");
                    }
                }
            }

            totalSw.Stop();
            Console.WriteLine();
            Console.WriteLine("=================================================================");
            Console.WriteLine($" Toplam: {passed + failed} | Başarılı: {passed} | Başarısız: {failed} | Süre: {totalSw.ElapsedMilliseconds} ms");
            Console.WriteLine("=================================================================");

            if (failures.Count > 0)
            {
                Console.WriteLine("Başarısız Testler:");
                foreach (string f in failures)
                {
                    Console.WriteLine(" - " + f);
                }
                return 1;
            }

            return 0;
        }
    }
}

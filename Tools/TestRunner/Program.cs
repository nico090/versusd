using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

/// <summary>
/// Corre los [Test] de un assembly de test de Unity sin abrir Unity.
/// </summary>
/// <remarks>
/// El Test Runner del Editor necesita el Editor, y la version que pide el proyecto no suele estar
/// instalada. Pero los tests que valen la pena aca son sobre funciones puras, y esas corren en
/// cualquier .NET: alcanza con cargar el DLL que ya compilo check-compile.ps1 y llamar a los
/// metodos por reflexion, resolviendo UnityEngine, Mirror y nunit desde donde el proyecto los tiene.
///
/// No reemplaza al Test Runner: lo que necesite una escena, un frame o un servidor levantado
/// —[UnityTest] y compania— se saltea y se informa como salteado.
/// </remarks>
static class TestRunner
{
    static readonly List<string> s_ProbeDirs = new List<string>();

    static int Main(string[] args)
    {
        string testDll = null;
        string filter = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--probe": s_ProbeDirs.Add(args[++i]); break;
                case "--filter": filter = args[++i]; break;
                default: testDll = args[i]; break;
            }
        }

        if (testDll == null || !File.Exists(testDll))
        {
            Console.Error.WriteLine("Falta el DLL de test. Uso: TestRunner <dll> [--probe <dir>]... [--filter <texto>]");
            return 2;
        }

        // El DLL de test referencia UnityEngine, Mirror, VContainer y nunit, que no estan al lado
        // suyo: se buscan por nombre en los directorios que pasa el script.
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string simple = new AssemblyName(e.Name).Name;
            foreach (string dir in s_ProbeDirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string hit in Directory.GetFiles(dir, simple + ".dll", SearchOption.AllDirectories))
                {
                    try { return Assembly.LoadFrom(hit); }
                    catch { /* seguimos probando: puede haber varias copias y solo una servible */ }
                }
            }

            return null;
        };

        Assembly assembly = Assembly.LoadFrom(testDll);
        int passed = 0, failed = 0, skipped = 0;

        foreach (Type type in assembly.GetTypes().OrderBy(t => t.Name))
        {
            if (filter != null && type.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            MethodInfo[] candidates = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
            var tests = candidates
                .Where(m => HasAttribute(m, "TestAttribute") && m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
                .OrderBy(m => m.MetadataToken)
                .ToList();

            // Todo lo que necesita el Editor para correr: [UnityTest], corrutinas, parametrizados.
            skipped += candidates.Count(m =>
                (HasAttribute(m, "TestAttribute") || HasAttribute(m, "UnityTestAttribute")) && !tests.Contains(m));

            if (tests.Count == 0) continue;

            Console.WriteLine(type.Name);
            var setUps = candidates.Where(m => HasAttribute(m, "SetUpAttribute")).ToList();
            var tearDowns = candidates.Where(m => HasAttribute(m, "TearDownAttribute")).ToList();

            foreach (MethodInfo test in tests)
            {
                // Una instancia por test, como hace NUnit: nada de estado colgado del anterior.
                object instance = Activator.CreateInstance(type);
                try
                {
                    foreach (MethodInfo setUp in setUps) setUp.Invoke(instance, null);
                    test.Invoke(instance, null);
                    foreach (MethodInfo tearDown in tearDowns) tearDown.Invoke(instance, null);

                    passed++;
                    Console.WriteLine("  OK      " + test.Name);
                }
                catch (Exception ex)
                {
                    failed++;
                    Exception real = ex is TargetInvocationException tie ? tie.InnerException : ex;
                    Console.WriteLine("  FALLA   " + test.Name);
                    foreach (string line in real.Message.Replace("\r", "").Split('\n'))
                    {
                        Console.WriteLine("          " + line);
                    }
                }
            }
        }

        Console.WriteLine();
        if (skipped > 0)
        {
            Console.WriteLine(skipped + " test salteados: necesitan el Editor (corri el Test Runner de Unity).");
        }

        Console.WriteLine(failed == 0
            ? passed + " tests pasan."
            : passed + " tests pasan, " + failed + " FALLAN.");

        return failed == 0 ? 0 : 1;
    }

    static bool HasAttribute(MethodInfo method, string attributeTypeName)
    {
        // Por nombre y no por tipo: nunit se carga por reflexion, asi que aca no hay referencia
        // estatica a sus atributos.
        return method.GetCustomAttributes().Any(a => a.GetType().Name == attributeTypeName);
    }
}

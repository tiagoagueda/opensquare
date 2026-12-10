using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace OpenSquare.Editor
{
    /// <summary>
    /// Saves the Burst assembly of every traffic job to a file, and says for each whether it holds fused
    /// multiply-adds or approximate reciprocals (which would make machines disagree) and whether its loops are
    /// vectorised (#565; docs/PERFORMANCE.md, "Traffic step"). The Burst Inspector's look, without its window,
    /// so it runs in batch mode:
    ///
    ///   Unity.exe -batchmode -nographics -projectPath . -executeMethod OpenSquare.Editor.BurstTrafficDump.Run -logFile Logs/burst-dump.log
    ///     -osburstdump file   where to write (optional; Logs/burst-traffic.txt by default)
    ///
    /// It quits with 0 when every job compiled with no fused multiply-add and no approximate reciprocal, 2 when
    /// one has them, 1 when something could not be compiled or found. Also in the menu: OpenSquare > Performance.
    /// com.unity.burst keeps the Inspector's compiler calls internal, so they are reached by reflection, by name
    /// (Burst 1.8: BurstReflection.FindExecuteMethods, BurstCompilerOptions.TryGetOptions,
    /// BurstInspectorGUI.GetDisassembly); a later Burst that renames them makes this say so in the file.
    /// </summary>
    public static class BurstTrafficDump
    {
        const string JobNamespace = "OpenSquare.Simulation.Traffic";
        const string JobAssembly = "OpenSquare.Simulation";
        const string DefaultPath = "Logs/burst-traffic.txt";

        /// <summary>
        /// The instruction sets each job is compiled for: the machine's own (what the editor runs), and AVX2, the
        /// first with fused multiply-add instructions, which Burst must not use in deterministic float mode.
        /// </summary>
        static readonly string[] Targets = { "Auto", "AVX2" };

        static readonly Regex Fma = new Regex(@"\b(v?f(n)?m(add|sub|addsub|subadd)\d*[ps][sd]|fmla|fmls|fmadd|fmsub|fnmadd|fnmsub)\b", RegexOptions.IgnoreCase);
        static readonly Regex Approximate = new Regex(@"\bv?(rcp|rsqrt)(ss|ps|14ss|14ps)\b", RegexOptions.IgnoreCase);
        static readonly Regex PackedFloat = new Regex(@"\bv?(add|sub|mul|div|min|max|sqrt|cmp\w*)ps\b", RegexOptions.IgnoreCase);
        static readonly Regex ScalarFloat = new Regex(@"\bv?(add|sub|mul|div|min|max|sqrt|cmp\w*)ss\b", RegexOptions.IgnoreCase);

        [MenuItem("OpenSquare/Performance/Save Burst Assembly of Traffic Jobs")]
        static void FromMenu()
        {
            int code = Dump(DefaultPath, out string summary);
            EditorUtility.DisplayDialog("Burst assembly of traffic jobs", summary + "\n\nSaved to " + Path.GetFullPath(DefaultPath) + (code == 0 ? "" : $"\n(exit code {code})"), "OK");
        }

        /// <summary>For <c>-executeMethod</c>: writes the file and quits with the code above.</summary>
        public static void Run()
        {
            string path = Arg("-osburstdump") ?? DefaultPath;
            int code = Dump(path, out string summary);
            Debug.Log($"OpenSquare: Burst assembly of the traffic jobs written to {Path.GetFullPath(path)} (code {code}).\n{summary}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
            }
        }

        static int Dump(string path, out string summary)
        {
            var head = new StringBuilder();
            var body = new StringBuilder();
            int code;
            try
            {
                code = Write(head, body);
            }
            catch (Exception e)
            {
                head.AppendLine("FAILED: " + e);
                code = 1;
            }

            summary = head.ToString();
            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, head + Environment.NewLine + body);
            return code;
        }

        static int Write(StringBuilder head, StringBuilder body)
        {
            Type burstCompiler = FindType("Unity.Burst.BurstCompiler");
            object globalOptions = burstCompiler?.GetField("Options", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            Assembly simulation = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == JobAssembly);
            head.AppendLine("Burst assembly of the traffic jobs (#565; docs/PERFORMANCE.md, \"Traffic step\")");
            head.AppendLine($"Unity {Application.unityVersion}, {SystemInfo.processorType} ({SystemInfo.processorCount} threads), {SystemInfo.operatingSystem}");
            head.AppendLine($"Burst package: {PackageVersion(burstCompiler)}; compilation enabled: {burstCompiler?.GetProperty("IsEnabled")?.GetValue(null) ?? "unknown"}");
            if (globalOptions == null || simulation == null)
            {
                head.AppendLine($"FAILED: {(globalOptions == null ? "Unity.Burst.BurstCompiler.Options" : JobAssembly)} not found.");
                return 1;
            }

            List<(Type job, MethodInfo method, bool isStatic)> targets = FindJobs(simulation, head);
            if (targets.Count == 0)
            {
                head.AppendLine($"FAILED: no [BurstCompile] job found in {JobNamespace}.");
                return 1;
            }

            MethodInfo tryGetOptions = globalOptions.GetType().GetMethod("TryGetOptions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo clone = globalOptions.GetType().GetMethod("Clone", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Func<MethodInfo, string, string> disassemble = Disassembler();
            if (tryGetOptions == null || clone == null || disassemble == null)
            {
                head.AppendLine("FAILED: Burst's TryGetOptions, Clone or GetDisassembly not found (a newer com.unity.burst?).");
                return 1;
            }

            int code = 0;
            head.AppendLine();
            head.AppendLine("Per job and instruction set: fused multiply-adds (must be 0), approximate reciprocals (must be 0), packed and scalar float operations, and LLVM's loop vectorisation remarks.");
            foreach ((Type job, MethodInfo method, bool isStatic) in targets.OrderBy(t => t.job.FullName, StringComparer.Ordinal))
            {
                object attribute = job.GetCustomAttributes(false).FirstOrDefault(a => a.GetType().FullName == "Unity.Burst.BurstCompileAttribute");
                string floatMode = attribute?.GetType().GetProperty("FloatMode")?.GetValue(attribute)?.ToString() ?? "?";
                string precision = attribute?.GetType().GetProperty("FloatPrecision")?.GetValue(attribute)?.ToString() ?? "?";
                head.AppendLine();
                head.AppendLine($"{job.FullName.Replace('+', '.')}: FloatMode {floatMode}, FloatPrecision {precision}{(floatMode == "Deterministic" ? "" : "  <-- NOT DETERMINISTIC")}");
                if (floatMode != "Deterministic")
                {
                    code = Math.Max(code, 2);
                }

                object options = clone.Invoke(globalOptions, null);
                SetProperty(options, "EnableBurstCompilation", true);
                SetProperty(options, "EnableBurstSafetyChecks", false); // as in a player
                SetProperty(options, "EnableBurstDebug", false);        // debug turns optimisations off
                var args = new object[] { isStatic ? method : (MemberInfo)job, null, false, true, false };
                if (!(bool)tryGetOptions.Invoke(options, args))
                {
                    head.AppendLine("  FAILED: no [BurstCompile] options for it.");
                    code = 1;
                    continue;
                }

                string baseOptions = (string)args[1];
                foreach (string cpu in Targets)
                {
                    string common = baseOptions + "\n--disable-warnings=BC1370;BC1322\n--target=" + cpu + "\n--debug=0\n";
                    string asm = disassemble(method, common + "--dump=Asm");
                    string passes = disassemble(method, common + "--dump=IRPassAnalysis");
                    if (asm == null || asm.StartsWith("Failed to compile", StringComparison.Ordinal) || asm.IndexOf("error BC", StringComparison.Ordinal) >= 0)
                    {
                        head.AppendLine($"  {cpu}: FAILED to compile: {First(asm, 400)}");
                        code = 1;
                        continue;
                    }

                    List<string> fma = Matching(asm, Fma);
                    List<string> approx = Matching(asm, Approximate);
                    int packed = Matching(asm, PackedFloat).Count, scalar = Matching(asm, ScalarFloat).Count;
                    List<string> vectorised = Lines(passes, "vectorized loop");
                    List<string> notVectorised = Lines(passes, "loop not vectorized");
                    head.AppendLine($"  {cpu}: fused multiply-adds {fma.Count}, approximate reciprocals {approx.Count}; float operations packed {packed}, scalar {scalar}; "
                        + $"loops vectorised {vectorised.Count}, not vectorised {notVectorised.Count}");
                    foreach (string line in fma.Concat(approx).Take(20))
                    {
                        head.AppendLine("    FOUND: " + line);
                    }

                    foreach (string line in vectorised.Concat(notVectorised).Distinct().Take(10))
                    {
                        head.AppendLine("    remark: " + First(line, 300));
                    }

                    if (fma.Count > 0 || approx.Count > 0)
                    {
                        code = Math.Max(code, 2);
                    }

                    body.AppendLine($"==================== {job.FullName.Replace('+', '.')}, target {cpu}: assembly");
                    body.AppendLine(asm);
                    body.AppendLine($"==================== {job.FullName.Replace('+', '.')}, target {cpu}: loop vectorisation remarks");
                    body.AppendLine(string.Join(Environment.NewLine, Lines(passes, "vectoriz")));
                }
            }

            head.AppendLine();
            head.AppendLine(code == 0 ? "RESULT: every traffic job compiled, with no fused multiply-add and no approximate reciprocal."
                : code == 2 ? "RESULT: fused multiply-adds, approximate reciprocals or a non-deterministic float mode found (see FOUND above)."
                : "RESULT: some job could not be compiled or found (see FAILED above).");
            return code;
        }

        /// <summary>Every [BurstCompile] job in the traffic's namespace, with the method Burst compiles for it (the job producer's Execute).</summary>
        static List<(Type, MethodInfo, bool)> FindJobs(Assembly simulation, StringBuilder head)
        {
            var found = new List<(Type, MethodInfo, bool)>();
            Type reflection = FindType("Unity.Burst.Editor.BurstReflection");
            MethodInfo find = reflection?.GetMethod("FindExecuteMethods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (find != null)
            {
                Type optionsType = find.GetParameters()[1].ParameterType;
                object result = find.Invoke(null, new[] { new List<Assembly> { simulation }, Enum.ToObject(optionsType, 1) }); // 1: without test assemblies
                if (result?.GetType().GetField("CompileTargets")?.GetValue(result) is IList targets)
                {
                    foreach (object target in targets)
                    {
                        Type t = target.GetType();
                        var job = (Type)t.GetField("JobType").GetValue(target);
                        if (job.Namespace == JobNamespace)
                        {
                            found.Add((job, (MethodInfo)t.GetField("Method").GetValue(target), (bool)t.GetField("IsStaticMethod").GetValue(target)));
                        }
                    }

                    return found;
                }
            }

            // Without Burst's own search: IJobParallelFor jobs through Unity's producer, by name.
            head.AppendLine("(Burst's job search not found: IJobParallelFor jobs found by name instead.)");
            Type producer = typeof(Unity.Jobs.IJobParallelForExtensions).GetNestedType("ParallelForJobStruct`1", BindingFlags.Public | BindingFlags.NonPublic);
            foreach (Type job in simulation.GetTypes())
            {
                if (job.IsValueType && job.Namespace == JobNamespace && typeof(Unity.Jobs.IJobParallelFor).IsAssignableFrom(job)
                    && job.GetCustomAttributes(false).Any(a => a.GetType().FullName == "Unity.Burst.BurstCompileAttribute") && producer != null)
                {
                    MethodInfo execute = producer.MakeGenericType(job).GetMethod("Execute", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (execute != null)
                    {
                        found.Add((job, execute, false));
                    }
                }
            }

            return found;
        }

        /// <summary>The Inspector's own GetDisassembly (method, options), or the compiler service's.</summary>
        static Func<MethodInfo, string, string> Disassembler()
        {
            MethodInfo inspector = FindType("Unity.Burst.Editor.BurstInspectorGUI")?.GetMethod("GetDisassembly", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                null, new[] { typeof(MethodInfo), typeof(string) }, null);
            if (inspector != null)
            {
                return (m, o) => (string)inspector.Invoke(null, new object[] { m, o });
            }

            MethodInfo service = FindType("Unity.Burst.LowLevel.BurstCompilerService")?.GetMethod("GetDisassembly", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                null, new[] { typeof(MethodInfo), typeof(string) }, null);
            return service == null ? null : (m, o) => (string)service.Invoke(null, new object[] { m, o });
        }

        static List<string> Matching(string text, Regex pattern) =>
            (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith(";", StringComparison.Ordinal) && !l.StartsWith("#", StringComparison.Ordinal)
                && !l.StartsWith(".", StringComparison.Ordinal) && pattern.IsMatch(Code(l))).ToList();

        /// <summary>The instruction part of an assembly line (without a trailing comment).</summary>
        static string Code(string line)
        {
            int comment = line.IndexOfAny(new[] { ';', '#' });
            return comment >= 0 ? line.Substring(0, comment) : line;
        }

        static List<string> Lines(string text, string containing) =>
            (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.IndexOf(containing, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        static string First(string text, int length) => text == null ? "(nothing)" : text.Length <= length ? text : text.Substring(0, length) + "...";

        static void SetProperty(object target, string name, object value) =>
            target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(target, value);

        static Type FindType(string fullName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(fullName, false);
                if (t != null)
                {
                    return t;
                }
            }

            return null;
        }

        static string PackageVersion(Type burstType)
        {
            if (burstType == null)
            {
                return "not found";
            }

            UnityEditor.PackageManager.PackageInfo info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(burstType.Assembly);
            return info != null ? $"{info.name} {info.version}" : burstType.Assembly.GetName().Version.ToString();
        }

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}

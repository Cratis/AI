// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace Cratis.AI.Workers.for_KubernetesWorkerSecretDelivery.given;

/// <summary>
/// Lays files out the way the kubelet mounts a <c>Secret</c>: links beside a <c>..data</c> directory.
/// </summary>
public class a_mounted_secret : Specification
{
    protected DirectoryInfo _source;
    protected DirectoryInfo _delivery;

    void Establish()
    {
        _source = Directory.CreateTempSubdirectory("secret-source-");
        _delivery = Directory.CreateTempSubdirectory("secret-delivery-");
        Directory.CreateDirectory(Path.Combine(_source.FullName, "..revision"));
        Directory.CreateSymbolicLink(Path.Combine(_source.FullName, "..data"), "..revision");
    }

    protected void Mount(string name, string content)
    {
        File.WriteAllText(Path.Combine(_source.FullName, "..revision", name), content);
        File.CreateSymbolicLink(Path.Combine(_source.FullName, name), Path.Combine("..data", name));
    }

    protected int Deliver()
    {
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-eu", "-c", KubernetesWorkerSecretDelivery.Script, "fixture", _source.FullName, _delivery.FullName })
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    void Destroy()
    {
        _source.Delete(recursive: true);
        _delivery.Delete(recursive: true);
    }
}

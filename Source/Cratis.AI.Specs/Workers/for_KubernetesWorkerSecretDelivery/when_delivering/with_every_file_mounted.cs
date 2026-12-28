// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerSecretDelivery.when_delivering;

public class with_every_file_mounted : given.a_mounted_secret
{
    int _exit;

    void Establish()
    {
        Mount(WorkerSecrets.FileName, "NAME='value'\n");
        Mount(WorkerSecrets.ReadyFileName, string.Empty);
        Mount(WorkerPromptFile.FileName, "the prompt");
        Mount(".hidden.json", "{}");
    }

    void Because() => _exit = Deliver();

    string PathOf(string name) => Path.Combine(_delivery.FullName, name);

    [Fact] void should_allow_the_worker_to_start() => _exit.ShouldEqual(0);
    [Fact]
    void should_deliver_every_file_and_nothing_else() =>
        _delivery.GetFileSystemInfos().Select(entry => entry.Name).Order(StringComparer.Ordinal).ShouldContainOnly(
            new[] { WorkerSecrets.FileName, WorkerSecrets.ReadyFileName, WorkerPromptFile.FileName, ".hidden.json" });
    [Fact] void should_deliver_the_content() => File.ReadAllText(PathOf(WorkerPromptFile.FileName)).ShouldEqual("the prompt");
    [Fact] void should_deliver_files_rather_than_links() => new FileInfo(PathOf(WorkerSecrets.FileName)).LinkTarget.ShouldBeNull();
    [Fact]
    void should_deliver_credentials_only_their_owner_can_read() =>
        ((OperatingSystem.IsWindows() ? UnixFileMode.None : File.GetUnixFileMode(PathOf(WorkerSecrets.FileName))) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead)).ShouldEqual(UnixFileMode.None);
}

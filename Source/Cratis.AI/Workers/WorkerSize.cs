// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers;

/// <summary>
/// How much of the cluster a worker container reserves - the size of the runner a session needs.
/// </summary>
/// <remarks>
/// Most sessions do not need what the heaviest ones do: resolving a merge conflict reads a few files and runs git, while
/// implementing a change builds and tests a solution. Pricing both at the same request wastes the cluster's schedulable
/// capacity on the small one. The consumer picks the size per job; the runtime options say what each size costs
/// (<see cref="WorkerRuntimeOptions.Light"/>, <see cref="WorkerRuntimeOptions.Heavy"/>), with <see cref="Standard"/> being
/// the options' own request and limit values.
/// <para>
/// A size is a floor, not a promise: a session that turned out to need more is run again one size up by the consumer.
/// </para>
/// </remarks>
public enum WorkerSize
{
    /// <summary>The runner most work uses: the runtime options' own CPU, memory and storage values.</summary>
    Standard = 0,

    /// <summary>A small runner for simple, tool-light work such as resolving a merge conflict.</summary>
    Light = 1,

    /// <summary>A large runner for work that builds and tests at scale.</summary>
    Heavy = 2
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.for_TierModelResolution.when_resolving_without_a_catalog;

public class with_an_unreleased_credential_envelope : Specification
{
    const string CredentialEnvelope = "enc:fake-envelope";

    TierModelResolved _resolution;

    void Because() => _resolution = TierModelResolution.Explain(
        new(AIProviderId.New(), AIProviderType.Anthropic, CredentialEnvelope),
        ModelTier.Balanced);

    [Fact] void should_leave_the_tier_unsatisfied() => _resolution.Source.ShouldEqual(TierModelSource.Unsatisfied);
    [Fact] void should_not_resolve_a_model() => _resolution.Model.ShouldEqual(ModelName.NotSet);
    [Fact] void should_explain_that_the_credential_could_not_be_read() => _resolution.Reason.ShouldContain("credential could not be read");
    [Fact] void should_not_disclose_the_credential_envelope() => _resolution.Reason.ShouldNotContain(CredentialEnvelope);
}

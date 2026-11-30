# Availability in Java

Not supported in this SDK: availability gates, audiences, operator suspension, provided values and the `/.cratis/availability` query. Nothing in a Java Arc host enforces a model's `available` or `provide` lines, and Stage does not render them into Java.

Instead, use the SDK's role and policy authorization for who may call and command validation for state-based refusals. Keep parts whose audiences or suspension must be enforced on a C# or Elixir Arc host, and let Java services call that host's commands and queries.

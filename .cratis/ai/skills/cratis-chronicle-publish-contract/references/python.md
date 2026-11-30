# Python boundary for published contracts

There is no Python application SDK, so Python code cannot publish to an outbox, register a subscription or observe an inbox. Have the owning service publish or consume the selected public contract. Hand only the public payload to the Python worker; a wire type alone does not authorize disclosure.

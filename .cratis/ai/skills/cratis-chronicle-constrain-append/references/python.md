# Keep the claim in the owning service

There is no Python application SDK. Send each claiming, releasing, closing or reopening write to the service that registers the store constraint, and propagate its constraint refusal to the caller. A Python lookup followed by a write cannot enforce uniqueness across writers.

# Python caller boundary

There is no Arc application SDK for Python. Call the owning service's query endpoint under the caller's authorized tenant scope. Opening the read-model database directly would bypass that service's access checks.

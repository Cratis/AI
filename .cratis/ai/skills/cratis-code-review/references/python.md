# Python review boundary

Python has no Cratis application SDK. Review the Python caller against the owning service's HTTP contract, including authentication, tenant scope and handling of a failed or ambiguous result. Review Chronicle appends and guarded decisions in the owning service with its SDK reference; do not reproduce the decision or append facts in the Python caller.

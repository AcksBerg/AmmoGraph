# Phase 8 plan

1. Verify and preserve source and local binary baselines. Capture the full stock 0.25.7 reference contract before changing web production code.
2. Integrate the client history locally. Retain the server project at the root and build the client under `Client/`.
3. Remove interactive web presentation and adapt legacy preference tests. Preserve reference STK computation and prove before-and-after DTO parity.
4. Build the coordinated release package from production binaries. Check manifests, identity, compatibility and clean and upgrade installation.
5. Run exact-package server, browser, native and connected Fika tests. Bound fixtures and audit retirement, resource counts, performance and reproducibility.
6. Prepare public materials, screenshots and German acceptance. Stop at local candidate readiness or a documented mandatory blocker. [Validation](validation.md) · [Gate status](release-gates.md)

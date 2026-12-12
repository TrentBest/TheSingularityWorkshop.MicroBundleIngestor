# Capability Intake — Pages Experience Contract

## Destination identity

**Destination:** Capability Intake / Contract Observatory  
**Repository:** TheSingularityWorkshop.MicroBundleIngestor  
**Narrative role:** The Contract Observatory receives an external API description, distills the supported contract into typed capability operations and ports, and hands the definition to Forge for composition.

The repository is a domain destination in the shared Workshop universe, not a separate narrative authority. StoryBuilder owns the shared destination register, visitor continuity, and narrative canon. This repository owns the technical claims and evidence below.

## Visitor journey

The arrival is a silent, user-paced five-beat sequence:

1. **Incoming signal** — an external contract arrives; it is not yet a capability.
2. **The raw promise** — an API description is not a GUI, running workflow, or permission to act.
3. **The Intake Chamber** — the Ingestor acquires and parses the supported contract subset.
4. **The distillation** — declared operations become typed definitions and connectable ports.
5. **The handoff** — the capability definition passes to Forge / FSM_COS; composition and execution belong downstream.

Visitors can move backward and forward, skip the opening, or replay it. Escape skips the sequence. Focus remains inside the modal arrival while it is open and returns to the page heading when the visitor enters the Observatory. Reduced-motion preferences suppress decorative motion. If JavaScript is unavailable, the arrival overlay is hidden and the underlying experience remains available.

After arrival, the Observatory presents three stations:

- **Capture:** URL acquisition, JSON parsing, recognized-root checks, and the bounded OpenAPI/Swagger subset.
- **Distill:** the source-backed mapping from API operations and declared inputs/outputs to capability ports and semantic hints.
- **Hand off:** the explicit ownership boundary between Ingestor, Forge / FSM_COS, the Experience host, and trusted host policy.

The JSON and capability diagrams are illustrative excerpts of the documented mapping. They are not output captured from a live parser invocation in the browser.

## Truth and evidence rules

The page distinguishes four categories:

- **Implemented:** behavior present in the repository's current source and covered by tests.
- **Partial:** a supported subset with known omissions.
- **Planned:** work not represented as implemented.
- **Illustrative:** a teaching diagram or browser-side explanation, not runtime telemetry.

The page must not claim that it executes the .NET parser, calls an external API, creates a MicroBundle, composes an Experience, executes a workflow, or enforces credentials/network/authorization policy. Those responsibilities are not implemented by this browser page.

The current parser supports URL acquisition through an injected `HttpClient`, OpenAPI/Swagger root recognition, path-item and operation parameters with operation-level overrides, inline OpenAPI request-body metadata, response declarations, and bounded local JSON Pointer reference-chain resolution (up to 16 hops) for parameters, request bodies, responses, and schema nodes. OpenAPI 3.1 schema `$ref` siblings are retained as conjunctive constraints alongside their referenced target; OpenAPI 3.0 / Swagger 2 legacy reference semantics remain unchanged. Its typed schema shape retains a primary type and OpenAPI 3.1 type-name unions (including `null`), format, nullable, original JSON enum values (including non-string values), object properties, array item schemas, inclusive numeric minimum/maximum, numeric JSON Schema `exclusiveMinimum`/`exclusiveMaximum` (including OpenAPI 3.0 and Swagger 2 boolean forms normalized against `minimum`/`maximum`), string minLength/maxLength and patterns, array minItems/maxItems, object minProperties/maxProperties, required property names, bounded `allOf`, `oneOf`, `anyOf`, and `not` composition branches, boolean or schema-valued `additionalProperties`, and discriminator property names with string mappings. Property, item, composition, and schema-valued additional-properties expansion is capped at depth three (root schema depth zero). Structural tolerance is bounded. External and path-item references, cyclic aliases and reference chains beyond 16 hops, deeper schema expansion, discriminator-driven subtype selection, other schema dialect differences, format-specific validation, unknown schema type keywords, and deliberate multi-media selection remain outside the current contract. The validator evaluates allOf conjunctions, anyOf when a branch is proven valid, oneOf when exact branch cardinality is conclusive, and not when the negated branch result is conclusive; ambiguous results caused by unsupported branch semantics remain unsupported. Separately, bounded structural instance validation is implemented for types/nullability, typed enums, numeric bounds, string lengths/patterns, array counts/items, object counts/required properties, and additional-properties rules; validation findings are capped to prevent unbounded output. See [the OpenAPI ingestion theory](theory/OPENAPI-INGESTION.md) for the detailed source-backed subset and security boundary.

Security declarations are part of the implemented contract subset: OpenAPI 3 `components.securitySchemes` and Swagger 2 `securityDefinitions` preserve API-key location/name, HTTP scheme and bearer format, OpenID Connect URL, OAuth flow endpoints/scopes, and global/operation security alternatives. Operation-level declarations override global requirements; an explicit empty operation list is preserved as an unauthenticated declaration. This is source metadata only. The page must not imply credential acquisition, secret storage, token refresh, scope enforcement, or authorization; those remain trusted-host responsibilities.

## Ownership and handoff

| Concern | Owner |
|---|---|
| URL acquisition, bounded contract parsing, typed API definitions, capability compilation, parser/compiler tests | MicroBundle Ingestor |
| Experience composition, presentation selection, and port wiring | Forge |
| MicroBundle composition | FSM_COS |
| Workflow execution | FSM_Execution and registered runtime handlers |
| Network policy, credentials, identity, authorization, and effects | Trusted host/runtime boundary |
| Shared narrative canon, destination register, and cross-repository continuity | StoryBuilder |
| CI evidence and governed Pages publication boundary | CiAi reusable workflow, invoked by this repository's Pages workflow |

A link or destination record is navigation, not proof of a runtime integration.

## Build provenance and publication

The Pages workflow builds and tests the .NET 10 solution, validates the static experience structure and its inline JavaScript, writes \`build.json\` with the exact source SHA and workflow run, then uploads the validated Pages artifact.

Publication is separate from validation. The deploy job runs only when either:

- a human dispatches the workflow on \`development\` with \`deploy=true\`; or
- a push to \`development\` has \`[deploy-pages]\` in its commit message.

A green build, validated artifact, StoryBuilder destination record, or public repository does not itself authorize publication. Do not describe a new source revision as live until a separately authorized deployment succeeds and the public route is checked.

## Source map

- [OpenApiUrlIngestor](../src/TheSingularityWorkshop.MicroBundleIngestor/Api/OpenApiUrlIngestor.cs)
- [CapabilityCompiler](../src/TheSingularityWorkshop.MicroBundleIngestor/Capabilities/CapabilityCompiler.cs)
- [API intermediate model](../src/TheSingularityWorkshop.MicroBundleIngestor/Api/ApiExperienceDefinition.cs)
- [Bounded structural validator](../src/TheSingularityWorkshop.MicroBundleIngestor/Api/ApiSchemaValidator.cs)
- [Structural validator regression tests](../tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/ApiSchemaValidatorTests.cs)
- [Composition validator regression tests](../tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/ApiSchemaCompositionTests.cs)
- [Canonical capability artifact serializer](../src/TheSingularityWorkshop.MicroBundleIngestor/Capabilities/CapabilityDefinitionSerializer.cs)
- [Canonical artifact regression tests](../tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/CapabilityDefinitionSerializerTests.cs)
- [OpenAPI and Swagger security ingestion tests](../tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/OpenApiSecurityTests.cs)
- [Pages source](../site/index.html)
- [Pages workflow](../.github/workflows/pages.yml)
- [OpenAPI ingestion theory](theory/OPENAPI-INGESTION.md)
- [Shared StoryBuilder coordination](https://github.com/TrentBest/StoryBuilder/issues/26)

![The Singularity Workshop animated moniker](https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Renderer/development/docs/assets/moniker.svg)

# TheSingularityWorkshop.MicroBundleIngestor

[Enter the Capability Intake experience](https://trentbest.github.io/TheSingularityWorkshop.MicroBundleIngestor/) · [Workshop narrative and destination map](https://trentbest.github.io/StoryBuilder/)


[![Sith Policy](assets/sith-policy.svg)](https://github.com/TrentBest/TheSingularityWorkshop.MicroBundleIngestor/actions/workflows/sith-policy.yml)
> **The ingestion boundary for turning external APIs into reusable capabilities.**

An API contract can be represented as a capability so an Experience can provide required data and invoke it without embedding a bespoke API client everywhere.

```mermaid
flowchart TD
  X[External API contract] --> I[Ingestion]
  I --> C[Capability definition]
  C --> B[MicroBundle]
  B --> E[Experience invocation]
```

## 🟦 01 What

It converts an external contract into a reusable capability definition. Ingestion and binding are distinct from invoking the external service.

## 🟣 02 Why

External APIs are often trapped inside application-specific clients. Treating an API contract as a capability gives Experiences a reusable composition boundary while keeping ingestion, data binding, and actual invocation distinct.

## 🔺 03 How

Separate external-contract ingestion from capability definition and runtime invocation. Content-producing APIs may also yield durable artifacts, which should have their own identity and lifecycle.

## 🟢 04 See it in a minute

Enter the [Capability Intake experience](https://trentbest.github.io/TheSingularityWorkshop.MicroBundleIngestor/) for the guided Capture → Distill → Hand off journey, then use the documented tests below to validate the current ingestion and capability contracts.

## 🟪 05 Documentation and theory

[Multiple API paths](#multiple-api-paths) · [Repository documentation](docs/) · [Pages Experience Contract](docs/PAGES_EXPERIENCE.md)

---

## Detailed guide

The Forge needs a way to turn an external capability into something an Experience can understand.

This repository is the ingestion and capability-definition boundary.

## The central idea

An API is not necessarily just something the application calls.

It can itself become a reusable MicroBundle:

    API contract
        |
        v
    capability definition
        |
        v
    MicroBundle
        |
        +-- required data
        +-- connected ports
        +-- FSM behavior
        |
        v
    API call on behalf of the Experience

That means an Experience can install a capability, provide the required data, connect that data to ports, and invoke the operation without embedding a bespoke API client.

## Multiple API paths

There are at least three useful paths.

### Capability API

The API contract becomes a reusable capability MicroBundle.

### Content-producing API

An API can produce durable or expensive content such as terrain, meshes, places, or world data. The result can become a separate content MicroBundle.

### Repository capability

The MicroBundle Repository is the first proving case.

Its capability is intentionally simple:

    Get(bundleId, version, contentHash)
    Put(artifact)

Forge is allowed to use Put. Other Experiences must not inherit Forge's publication authority.

The Ingestor therefore models the repository as a capability with an explicit Forge-only publication policy. The policy is descriptive; the repository host must enforce it.

## OpenAPI is an adapter, not the domain

The current URL adapter accepts OpenAPI/Swagger JSON and reduces it to a typed API definition. `CapabilityDefinitionSerializer` emits canonical JSON for the compiled definition and a SHA-256 byte-identity hash; this is a deterministic capability artifact, not a completed MicroBundle.

    URL
      |
      v
    OpenApiUrlIngestor
      |
      v
    ApiExperienceDefinition
      |
      v
    CapabilityCompiler
      |
      v
    CapabilityDefinition
      |
      v
    Forge

The capability model is transport-neutral. OpenAPI is only one way to discover a capability.

Future adapters can ingest other sources without changing the capability domain.

## Ports

Each capability operation exposes input and output ports.

The Ingestor supplies facts and semantic hints. Forge decides how those ports should be presented and wired.

For example:

- latitude and longitude can become one location control;
- an enum can become a selection control;
- a numeric constraint can become a slider;
- credentials can become a credential binding.

The Ingestor does not become a GUI framework.

## Visual Studio

The repository includes the traditional solution used by Visual Studio, containing:

- TheSingularityWorkshop.MicroBundleIngestor — executable/tooling project.
- TheSingularityWorkshop.MicroBundleIngestor.Tests — xUnit test project.

The solution is named TheSingularityWorkshop.MicroBundleIngestor.sln. The newer .slnx representation is retained as well.

## Current implementation

The current development line includes:

- OpenAPI/Swagger JSON ingestion from a URL, with HTTP-success and JSON parsing checks, a JSON-object root requirement, and bounded tolerance for malformed path/media nodes;
- canonical API definitions extracted from top-level paths, HTTP operations, path-item and operation-level parameters (including operation overrides), inline request bodies, and response declarations;
- capability compilation: parameters and inline request bodies become input ports, while response status codes become output ports;
- semantic port hints for geographic coordinates, locations, enumerations, and JSON request/response content;
- explicit current parser limits: bounded local JSON Pointer reference chains (up to 16 hops) are resolved for parameters, request bodies, responses, and schema roots; OpenAPI 3.1 schema `$ref` siblings are retained conjunctively with referenced schemas, while OpenAPI 3.0 / Swagger 2 legacy reference behavior remains unchanged; cyclic aliases, external references, and path-item references remain unsupported; nested object properties and array item schemas are retained to a maximum depth of three; OpenAPI 3.1 type unions (including `null`) and numeric JSON Schema exclusive bounds are retained alongside formats, string enums, nullable, inclusive numeric bounds, string lengths, item counts, object property counts, string patterns, and required property names; bounded `allOf`, `oneOf`, `anyOf`, and `not` branches, original JSON enum values, boolean or schema-valued `additionalProperties`, and discriminator property names/string mappings are retained (nested schema expansion remains depth-three bounded); discriminator-driven subtype selection, full JSON Schema/OpenAPI validation, and other dialect differences remain unsupported; OpenAPI 3.0 and Swagger 2 boolean exclusive-bound forms are normalized into the typed numeric exclusive-bound model; request-body parsing selects the first media type;
- a bounded `ApiSchemaValidator` for JSON instance types/nullability, typed enums, numeric bounds, string lengths and regex patterns, array counts/items, object counts/required properties, and additional-properties rules; `allOf` is evaluated conjunctively, `anyOf` requires at least one proven-valid branch, `oneOf` checks exact branch cardinality, and `not` rejects a proven-valid negated branch; inconclusive composition caused by unsupported branch semantics remains explicitly unsupported. Discriminator subtype selection, format-specific validation, and unknown type keywords remain unsupported; findings are bounded to 256 plus a truncation marker ([implementation](src/TheSingularityWorkshop.MicroBundleIngestor/Api/ApiSchemaValidator.cs), [structural tests](tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/ApiSchemaValidatorTests.cs), [composition tests](tests/TheSingularityWorkshop.MicroBundleIngestor.Tests/ApiSchemaCompositionTests.cs));
- OpenAPI 3 security schemes and Swagger 2 security definitions, including API-key placement, HTTP/bearer metadata, OAuth flow endpoints/scopes, global requirements, and operation-level overrides (including explicit no-security overrides); these are descriptive contract facts, not credential handling or authorization enforcement;
- the MicroBundle Repository capability definition;
- Forge-only repository Put policy metadata;
- unit tests for successful and failed API ingestion, malformed structural-node handling, and an end-to-end ingestion-to-capability pipeline assertion;
- deterministic, transport-neutral domain types plus canonical capability-definition JSON with recursively sorted object keys and a SHA-256 hash of the exact UTF-8 artifact bytes; this identifies the serialized definition bytes, not semantic identity, a MicroBundle ID, or publication authority;
- build validation through GitHub Actions.

The Repository capability can be printed with:

    MicroBundleIngestor --repository

An OpenAPI capability can be generated with:

    MicroBundleIngestor <openapi-or-swagger-json-url>

## REST integration

The REST NuGet package is intentionally isolated behind an explicit project property:

    UseMicroBundleRepositoryRest=true

The package is not a core dependency of the ingestion domain.

This is deliberate. The package currently has a publication/feed dependency, and this repository must remain buildable without silently substituting a project reference or coupling the capability model to HTTP transport.

Once the REST package is available from an approved feed, the integration path is:

    Forge / Ingestor
        |
        v
    capability definition
        |
        v
    MicroBundleRepository.Rest
        |
        v
    IMicroBundleRepository
        |
        v
    Repository host

No NuGet publication is performed by this repository.

## Documentation

- docs/DOMAIN.md — domain model, capability paths, ports, authorization boundary.
- docs/PAGES_EXPERIENCE.md — visitor journey, evidence rules, ownership handoff, accessibility, and publication contract.
- docs/THEORY.md — address-space efficiency, sparse representation, and capability-space theory.

## Architecture boundary

This repository is not:

- Forge;
- a GUI framework;
- a general REST client;
- a storage provider;
- an Experience runtime;
- or a replacement for FSM_COS.

Its responsibility is to turn discovered capabilities into precise, reusable definitions that Forge can compose into Experiences.

The eventual path is:

    external capability
        |
        v
    ingestion
        |
        v
    capability definition
        |
        v
    deterministic MicroBundle
        |
        v
    Forge
        |
        v
    Experience
        |
        v
    FSM execution

---

<p align="center">
  <a href="https://github.com/TrentBest/TheSingularityWorkshop" aria-label="The Singularity Workshop living avatar">
    <img src="https://raw.githubusercontent.com/TrentBest/WebPage/development/TheSingularityWorkshop/wwwroot/Images/TheSingularityWorkshopLivingAvatar.svg" alt="The Singularity Workshop living avatar — a digital vortex converging on its central eye" width="112" />
  </a><br />
  <strong>The Singularity Workshop</strong><br />
  <em>If a picture is worth a thousand words, what is a living picture worth?</em><br />
  <a href="https://github.com/TrentBest">GitHub</a> · <a href="https://www.patreon.com/TheSingularityWorkshop">Support the Workshop</a>
</p>

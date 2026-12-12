# MicroBundle Ingestor Domain

The Ingestor is the boundary between an external capability and Forge.

The important output is not an HTTP document. It is a capability definition that can become a MicroBundle and can therefore be supplied to an Experience through ports.

The domain separates:

1. Source description — how a capability was discovered.
2. Capability definition — what the capability can do and what data it requires or produces.
3. Experience composition — how Forge presents and wires that capability.

## A capability is a callable contract

A capability exposes operations. Each operation exposes ports.

~~~
Experience
   |
   +-- user/location data -----> latitude port
   +-- user/category data -----> category port
   |
   v
+-----------------------------+
|       API MicroBundle       |
|                             |
|  findPlaces operation       |
|     ^ inputs                |
|     |                       |
|     v outputs               |
+-----------------------------+
   |
   v
returned capability data
~~~

The Experience does not need to know how the remote service is implemented.

## Multiple API paths

### 1. Capability MicroBundle

The API itself becomes a reusable MicroBundle.

~~~
Add API MicroBundle
      |
      v
provide required data
      |
      v
connect data to ports
      |
      v
invoke operation
      |
      v
API call occurs on behalf of the Experience
~~~

### 2. Content-producing API

An API may return expensive or durable content.

~~~
API capability
      |
      v
request
      |
      v
terrain / mesh / places / world data
      |
      v
content MicroBundle
      |
      v
reusable Experience content
~~~

The API contract and returned content are different artifacts.

### 3. Repository capability

The MicroBundle Repository is deliberately a proving case.

Its conceptual API is:

~~~
Get(bundleId, version, contentHash)
Put(artifact)
~~~

Forge can consume this capability to publish MicroBundles.

The intended authorization distinction is:

~~~
                 MicroBundle Repository
                         |
              +----------+----------+
              |                     |
             Get                    Put
              |                     |
       allowed consumers      Forge only
~~~

The capability definition can declare this policy, but policy metadata is not enforcement. The repository host must enforce that only the Forge identity can perform Put.

## Why ports matter

OpenAPI tells us about transport and schema. It does not fully determine the Experience.

For example:

- latitude + longitude may become one map/location control;
- an enum may become a selection control;
- a required numeric range may become a slider;
- an authentication requirement may become a credential binding.

Therefore:

~~~
OpenAPI / external contract
        |
        v
     Ingestor
        |
        v
capability + semantic hints
        |
        v
      Forge
        |
        +-- GUI choice
        +-- FSM behavior
        +-- port wiring
        |
        v
     Experience
~~~

The Ingestor supplies facts and hints, including a bounded schema shape: primary type and OpenAPI 3.1 type-name unions (including `null`), format, nullable, original typed JSON enum values, object properties, array items, inclusive numeric minimum/maximum, numeric JSON Schema `exclusiveMinimum`/`exclusiveMaximum` plus OpenAPI 3.0 and Swagger 2 boolean exclusive-bound normalization, string length and pattern constraints, array item counts, object property counts, required property names, `allOf` / `oneOf` / `anyOf` / `not` composition branches, boolean or schema-valued `additionalProperties`, and discriminator property names/string mappings. Local JSON Pointer reference chains are followed up to 16 hops; OpenAPI 3.1 schema `$ref` siblings are preserved as an additional `allOf` constraint alongside the referenced schema, while OpenAPI 3.0 / Swagger 2 legacy reference behavior remains unchanged. Cyclic aliases are rejected, while external and path-item references remain unsupported. Property, item, composition, and schema-valued additional-properties expansion is capped at depth three. These fields preserve contract facts; preservation alone does not enforce them. The dedicated `ApiSchemaValidator` evaluates a bounded structural subset described below. It evaluates `allOf` conjunctively, `anyOf` when a branch is proven valid, `oneOf` when branch cardinality is conclusive, and `not` when the negated branch result is conclusive. Unsupported branch semantics remain explicit rather than being treated as a pass. Discriminator-driven subtype selection remains unsupported. Forge remains responsible for Experience composition.

## Determinism

A capability definition should produce stable bytes when its represented data is unchanged. `CapabilityDefinitionSerializer` now emits compact JSON with recursively ordinal-sorted object keys and preserves array order. It returns a `CapabilityDefinitionArtifact` containing the capability ID, media type, canonical JSON, and a SHA-256 hash of the exact UTF-8 JSON bytes.

~~~
Capability definition
      |
      v
canonical capability JSON
      |
      v
SHA-256 byte-identity hash
      |
      v
separate MicroBundle packaging boundary
~~~

The hash identifies these serialized bytes. It does not identify semantic equivalence across differently ordered arrays or differently represented numeric source tokens, and it is not a MicroBundle ID, version, publication action, or authorization grant. MicroBundle packaging and repository publication remain separate responsibilities.

## Security boundary

A MicroBundle describing a capability does not grant authority by itself.

The execution host must establish caller identity, allowed operations, credential ownership, resource limits, network policy, and write restrictions.

For the Repository, the intended rule is explicit:

> microbundle.put is a Forge-only capability.

Other Experiences may consume repository Get when appropriate, but they must not inherit Forge's publication authority.

## Security declarations are contract facts, not authority

OpenAPI 3 security schemes and Swagger 2 security definitions are retained as source-backed capability metadata. The model preserves API-key placement, HTTP authentication scheme and bearer format, OpenID Connect URL, OAuth flow endpoints and scopes, plus the global and operation-level security requirement alternatives.

Within one security requirement object, the listed schemes are conjunctive; separate objects in the requirements array are alternatives. An operation-level requirement list overrides the document-level list, including an explicit empty list that declares no security requirement for that operation. An absent operation-level list inherits the document-level requirements.

These declarations describe what the external contract says. They do not acquire, store, request, or validate credentials and do not authorize a caller. The trusted host/runtime remains responsible for identity, secret custody, token acquisition and refresh, scope enforcement, outbound network policy, and actual authorization. Forge may use the declarations when composing an Experience, but must not treat descriptive metadata as a grant of authority.

## Non-goals

This repository does not:

- become Forge;
- become a GUI framework;
- become a general REST client;
- hard-code an Experience for one API;
- require a particular storage provider;
- equate an OpenAPI document with a finished MicroBundle.

Those responsibilities remain at their appropriate architectural boundaries.

## Structural validation boundary

`ApiSchemaValidator` evaluates the currently preserved structural subset against a `JsonElement` and returns path-addressed findings. `CapabilityDefinitionSerializer` creates a deterministic JSON handoff artifact without claiming to materialize a MicroBundle. Implemented checks include value types and nullable values, typed enum values, inclusive and numeric exclusive bounds, Unicode-scalar string lengths and regex patterns (with a bounded timeout), array counts and item schemas, object property counts, required properties, declared property schemas, and boolean/schema-valued additional-properties rules.

Findings distinguish errors from unsupported evaluation. Composition (`allOf`, `oneOf`, `anyOf`, `not`) is evaluated when its branch results are conclusive; ambiguous outcomes caused by unsupported branch semantics remain unsupported. Discriminator-driven subtype selection and format-specific validation are explicitly unsupported. The same depth-three recursion limit applies. Unknown type keywords are reported as unsupported, and findings are bounded to 256 plus one truncation marker. An empty finding list therefore means only that the implemented checks found no violation, not that the complete source schema has been certified.
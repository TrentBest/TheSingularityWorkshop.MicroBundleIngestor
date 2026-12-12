# From OpenAPI JSON to a capability definition

## 1. The problem: ingest a contract, not an Experience

An external API description is useful input, but it is not yet a Workshop capability. OpenAPI describes an HTTP-facing contract: servers, paths, operations, parameters, and responses. An Experience needs a more stable conceptual boundary: operations with named inputs and outputs that a composition system can connect.

MicroBundleIngestor currently demonstrates the first transformation:

```
OpenAPI / Swagger JSON URL
          |
          v
     HttpClient GET
          |
          v
   JSON document parse
          |
          v
 ApiExperienceDefinition
          |
          v
   CapabilityCompiler
          |
          v
 CapabilityDefinition
```

The result is a transport-neutral capability description. It is not a completed MicroBundle, an executable API client, or a composed Experience.

## 2. Input boundary: URL to JSON document

The current entry point is `OpenApiUrlIngestor.IngestAsync(Uri, CancellationToken)`.

The method:

1. rejects a null URI;
2. issues an HTTP GET through the injected `HttpClient`;
3. calls `EnsureSuccessStatusCode`, so non-success HTTP responses fail through the standard HTTP exception path;
4. parses the response stream as JSON;
5. requires the root object to contain either an `openapi` or `swagger` property;
6. reads the API title, description, and version from `info`, using the source host as the title fallback;
7. extracts the supported server and operation details.

The HTTP client is injected. The class does not construct its own handler or establish a host-specific network policy.

### Failure behavior visible in source

| Condition | Current behavior |
|---|---|
| Null source URI | Argument-null exception |
| HTTP non-success response | `EnsureSuccessStatusCode` throws |
| Invalid JSON | JSON parser exception |
| Root is not a JSON object | `InvalidDataException` |
| Root has neither `openapi` nor `swagger` | `InvalidDataException` |
| Missing or non-array `servers` | Empty server list |
| Missing or non-object `paths` | Empty operation list |
| A path item is not an object | That path item is skipped |
| A request/response media entry is not an object | Media type is retained; schema type is omitted |

The test suite includes dedicated assertions for non-success HTTP responses, malformed JSON, non-OpenAPI documents, non-object document roots, malformed path items, and malformed media entries. Structural tolerance is deliberately bounded: malformed nodes are skipped or reduced to the metadata that can be read safely; this is not a full schema validator.

## 3. The intermediate representation

The ingestor creates an `ApiExperienceDefinition` containing:

- source URL;
- title, description, and API version;
- server URLs and optional descriptions;
- operations;
- declared security schemes and document-level security requirements.

Each operation currently carries:

- operation ID (or a generated fallback of `METHOD path`);
- normalized uppercase HTTP method;
- path, summary, and description;
- path-item and operation-level parameters, with operation-level overrides by `(name, in)`;
- request-body metadata (required flag, description, first media type, and shallow schema type), when an inline request body is present;
- responses;
- optional operation-level security requirements, where an explicit empty list overrides rather than inherits document-level requirements.

A parameter records its name, location, required flag, description, and a bounded schema shape. Request bodies remain separate from ordinary parameters and retain required/description plus the first media type and its schema shape. Responses retain their status-code key, description, first discovered media type, and schema shape. The schema shape includes a primary type plus the original type-name set (including OpenAPI 3.1 `null` unions), format, nullable, original JSON enum values (including strings, numbers, booleans, and null), object properties, array items, inclusive numeric minimum/maximum, numeric JSON Schema `exclusiveMinimum`/`exclusiveMaximum` (with OpenAPI 3.0 and Swagger 2 boolean forms normalized against their paired `minimum`/`maximum` values), string minLength/maxLength and patterns, array minItems/maxItems, object minProperties/maxProperties, required property names, bounded `allOf`, `oneOf`, `anyOf`, and `not` composition, boolean or schema-valued `additionalProperties`, and discriminator property names with string mappings. Property, item, composition, and schema-valued additional-properties expansion stops at a maximum depth of three; the root schema is depth zero. String enum values remain available separately for downstream selection hints.

Security scheme metadata is represented as typed records. OpenAPI 3 `components.securitySchemes` and Swagger 2 `securityDefinitions` retain scheme name/type, API-key parameter name and location, HTTP scheme and bearer format, OpenID Connect URL, and OAuth flow authorization/token/refresh URLs and scopes. Global and operation-level security requirement arrays are retained. Schemes within one requirement object are conjunctive; separate objects are alternatives. An absent operation-level list inherits global requirements, while an explicit empty list overrides them.

This representation intentionally does not expose raw JSON nodes to the capability compiler. The compiler consumes the typed records instead of depending directly on the OpenAPI document structure.

## 4. Compilation: API contract to capability ports

`CapabilityCompiler.Compile` maps every API operation to a `CapabilityOperationDefinition`.

The current mapping is direct:

- each parsed API parameter becomes an input port;
- an inline request body becomes one input port named `body`;
- each parsed response becomes an output port named `response-{statusCode}`;
- the API method and path remain attached to the operation;
- the capability kind is `RemoteApi`;
- the capability ID is currently derived from trimmed title and API version.
- document-level security schemes/requirements are copied to the capability, and each operation carries its own effective requirements (operation override or inherited document defaults).

For parameter input ports, the compiler uses the parsed schema type, falling back to `string`. A request-body input uses its parsed schema type, falling back to `unknown`, and carries the required flag. Output ports use the parsed response schema type, falling back to `unknown`.

The current semantic hints are deliberately modest:

- parameter names containing `latitude` or `longitude` map to `geographic-coordinate`;
- parameter names containing `location` map to `location`;
- parameters with string enum values map to `enumeration`;
- JSON response and request-body content types map to `json`; non-JSON request-body content types are retained as the semantic hint.

These are hints for a downstream composer, not authoritative UI instructions. Forge remains responsible for deciding how ports are presented, grouped, bound, and invoked.

## 5. Worked example: Places API

The test fixture in `OpenApiUrlIngestorTests.IngestAsync_ExtractsOperationsAndParameters` supplies an OpenAPI JSON document with:

- title `Places API`;
- version `1.2.0`;
- one server;
- `GET /places`, operation ID `findPlaces`;
- required numeric `latitude` input;
- optional `category` input with `restaurant` and `museum` enum values;
- a `200` response whose first media type is `application/json` and whose schema type is `array`.

The test asserts that ingestion retains the title, operation method and path, parameter count and enum values, and response status and schema type.

`CapabilityDefinitionTests.Compiler_ConvertsApiParametersIntoInputPorts` separately verifies the compiler mapping for the same conceptual operation: two input ports, geographic-coordinate and enumeration hints, one output port, array value type, and JSON semantic hint.

The `OpenApiCapabilityPipelineTests.IngestAndCompile_ProducesCapabilityWithInputAndOutputPorts` test now exercises both transformations in one call path:

```
HTTP/JSON fixture
      -> ApiExperienceDefinition
      -> CapabilityDefinition
      -> asserted input/output ports
```

It verifies the operation identity and HTTP method/path, required numeric latitude input, optional enum category input, and JSON array response output. This is an end-to-end test of the currently supported subset, not evidence of full OpenAPI compatibility.

The focused `OpenApiRequestBodyTests.IngestAndCompile_MapsInlineRequestBodyToRequiredInputPort` test verifies an inline required `application/json` body with an object schema becomes a required `body` input port with the `json` semantic hint. A second test verifies that absent request bodies remain null.

## 6. Important implementation limits

The current parser is a narrow first adapter, not a complete OpenAPI implementation. It follows bounded local JSON Pointer `$ref` chains (up to 16 hops) for parameters, request bodies, responses, and schema nodes. In OpenAPI 3.1 schema objects, sibling constraints beside `$ref` are retained and evaluated conjunctively with the referenced schema; legacy OpenAPI 3.0 / Swagger 2 reference semantics continue to use the referenced target without applying schema siblings. Alias cycles, external references, and path-item references are rejected or remain unsupported. Recursive schema shapes are expanded only within the existing maximum schema depth of three. The following are not represented by the current model/parser path:

- external `$ref` resolution and path-item references;
- cyclic `$ref` alias chains (rejected) and reference chains longer than 16 hops;
- discriminator-driven subtype selection and validation (the property name and mapping metadata are retained only); schema dialect differences beyond the retained JSON Schema 2020-12 type-union and numeric exclusive-bound fields;
- schema expansion deeper than three nested property/item levels;
- full JSON Schema/OpenAPI validation: the dedicated validator evaluates only the bounded subset described in section 7; discriminator subtype selection, format-specific validation, and other dialect semantics remain unsupported; composition keywords are evaluated only where branch results are conclusive;
- security-scheme `$ref` resolution and unsupported vendor-specific authentication extensions;
- links, callbacks, webhooks, and server-variable expansion;
- a deliberate selection policy for multiple request-body or response media types (the current parser takes the first media type);
- validation of the OpenAPI/Swagger version value beyond checking that the corresponding root property exists.

A document can therefore contain valid OpenAPI features that this representation silently omits. Consumers must not interpret absence from the compiled capability as proof that the source contract had no such feature. Security declarations are preserved only as contract metadata: the ingestor does not acquire credentials, store secrets, obtain or refresh tokens, enforce scopes, or authorize invocation. Those responsibilities remain with the trusted host/runtime.


## 7. Bounded structural instance validation

`ApiSchemaValidator.Validate(JsonElement, ApiSchemaDefinition)` evaluates the structural subset already preserved by the intermediate model. It returns a list of `ApiSchemaValidationIssue` records containing a stable code, JSON path, message, and `IsError` flag. The validator does not throw merely because an instance violates a declared constraint; callers can inspect and present all findings.

The currently evaluated constraints are:

- JSON value types, including integer versus number and nullable values;
- typed JSON enum values (with string-enum compatibility for older model instances);
- inclusive minimum/maximum and numeric exclusive minimum/maximum;
- Unicode-scalar string minLength/maxLength and regular-expression patterns;
- array minItems/maxItems and recursively validated item schemas;
- object minProperties/maxProperties, required properties, declared property schemas, boolean `additionalProperties: false`, and schema-valued additional properties.

Regular-expression evaluation has a 100 ms timeout. The validator caps reported findings at 256 plus one truncation marker and reports unknown type keywords as unsupported. Invalid expressions and timeouts produce non-error unsupported findings rather than allowing an unbounded evaluation. Values outside the decimal range for numeric bounds are also reported as unsupported. Recursive validation is capped at the same depth-three boundary as schema expansion.

This is a useful structural validator, not complete JSON Schema or OpenAPI validation. The validator evaluates `allOf` as a conjunction, `anyOf` when at least one branch is conclusively valid, `oneOf` when exact branch cardinality can be determined, and `not` when the negated branch result is conclusive. When unsupported semantics make a composition result indeterminate, it emits an unsupported finding rather than guessing. Discriminator-driven subtype selection and format-specific validation remain unsupported. Unknown schema type names are not rejected solely because the validator does not recognize them. External/path-item reference resolution and the other parser limitations in the preceding section remain unchanged. OpenAPI 3.0 and Swagger 2 boolean exclusive bounds are normalized to numeric strict bounds using the paired inclusive keyword; OpenAPI 3.1 continues to use numeric exclusive-bound values.

The distinction matters: an empty issue list means no implemented check found a violation; it does not certify every preserved or source-declared schema keyword. Callers must treat unsupported findings as an incomplete evaluation, not silently as a pass.

## 8. Security and operational boundary

The current `OpenApiUrlIngestor` performs a GET against the supplied URI using its injected `HttpClient`. The class itself does not enforce:

- an allowed scheme or host list;
- DNS/IP filtering or protection against private-network and loopback targets;
- redirect policy;
- response-size or decompression limits;
- request timeouts;
- credential isolation;
- content-type policy.

Those controls must be supplied by the host that configures the HTTP client and accepts ingestion requests. In particular, do not expose arbitrary URL ingestion to untrusted callers without an explicit outbound-network policy. OpenAPI security scheme and requirement metadata is now preserved in the typed API and compiled capability records, including Swagger 2 compatibility and operation-level overrides. This is descriptive contract data only: the ingestor does not acquire credentials, store secrets, obtain or refresh tokens, enforce OAuth scopes, or authorize remote operations. A capability definition does not enforce the repository's Forge-only write rule. Those controls remain the responsibility of the trusted host/runtime.

The separate Repository capability definition declares `microbundle.get` and `microbundle.put`, with a Forge access-policy entry. The domain documentation correctly treats this metadata as a declaration only: the repository host must enforce caller identity and operation authorization.

## 9. Architectural ownership

The boundaries should remain distinct:

| Concern | Owner |
|---|---|
| Acquire and interpret an external API description | MicroBundleIngestor |
| Produce typed API and capability definitions | MicroBundleIngestor |
| Decide Experience layout, controls, and port wiring | Forge |
| Store and retrieve immutable MicroBundle artifacts | MicroBundleRepository |
| Compose artifacts and materialize runtime representations | FSM_COS |

| Execute workflow/state behavior | FSM_Execution and the registered runtime handlers |
| Enforce network, identity, credentials, and operation permissions | Trusted host/runtime boundary |

Ingestion is not a workflow scheduler. It may expose an ingestion operation as a capability for an execution system to invoke, but it must not become the authoritative owner of workflow orchestration.

## 10. Next evidence to add

The most valuable next increments are testable and bounded:

1. Continue discriminator-driven polymorphic resolution and broader schema-dialect coverage, keeping unsupported findings explicit until implemented.
2. Continue adding tests for unsupported-but-valid OpenAPI constructs so omissions are explicit rather than mistaken for complete ingestion.
3. Add host-level tests for outbound URL policy, redirect handling, timeouts, and response limits wherever the production host configures the injected `HttpClient`.
4. Define the separate MicroBundle packaging contract. Stable capability-definition JSON and its SHA-256 byte hash are implemented; do not conflate this intermediate artifact with a MicroBundle, semantic identity, BundleId/version, or publication.

Do not claim full OpenAPI compatibility or completed MicroBundle materialization until those behaviors are implemented and covered.
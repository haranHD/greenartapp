# GreenArt Gemini Search grounding pilot

## Status

The workspace model is `gemini-3-flash-preview`. Google lists Search grounding for this model. The configured project returned HTTP 429 on the one approved live attempt. GreenArt's regular adapter sends `generateContent` without a tools field and uses authorized page excerpts. The isolated test constructs a Search-enabled request through fake HTTP transports. Application code, frontend, production credentials and database configuration were left as found. [Gemini model features](https://aistudio.google.com/docs/models/gemini-3-flash-preview)

One approved live request for Bhavani was sent. Google rejected it with HTTP 429 `RESOURCE_EXHAUSTED` after 0.54 seconds. There was no candidate to display. Google’s standard Search grounding terms restrict analysis, transformation, storage and reuse of grounded results and Search Suggestions. They limit display to the requesting end user with the associated suggestions. Consequently this pilot can assess the direct-display experience, while structured extraction, .NET conversion of grounded prices, automated source validation and a retained market-data report require applicable permission covering those uses. The operational fields in this report can be updated without retaining the grounded response. [Gemini API terms](https://aistudio.google.com/docs/terms#grounding-with-google-search)

## Isolated request

- **Method and endpoint** `POST https://generativelanguage.googleapis.com/v1beta/models/gemini-3-flash-preview:generateContent`
- **Tool** `"tools": [{"googleSearch": {}}]`
- **Generation settings** One request and candidate with `maxOutputTokens: 4096` in the mock and live request envelopes. The prompt asks for five labeled sections suitable for direct display. No JSON schema is forced for this pilot.
- **Authentication** `x-goog-api-key` server-side header in the protocol. The test supplied a nonsecret fixture value.
- **Inputs** Exact pin and administrative labels. The pilot pin is the supplied `11.4471, 77.6840`. The existing strict reverse geocoding service resolved the fixture's Bhavani locality and taluk, Erode district, and Tamil Nadu state through mock transport. The live call used the coordinates and administrative labels supplied in the approval, omitting taluk because it was not included. It made no geocoding request. Existing location autocomplete/details or strict reverse geocoding should confirm the remaining locations before those calls are approved.

The following prompt is the one used by the isolated test, followed by the serialized location.

```text
Act as a professional real estate market research expert specializing in Tamil Nadu, India.
Research current land market prices for the supplied point using live Google Search.
Report separate sections for agricultural dry land, agricultural wet land, residential land, commercial land and industrial land.
For each category give the low, central indicative and high INR price per cent supported by evidence,
supporting listings and source links, original observation or listing dates, geographic relevance,
confidence and the estimation basis. Explain any missing range. Research nearby villages where
relevant and name the actual location of each observation. Investigate available evidence about
road connectivity, infrastructure, development, agricultural potential and commercial potential.
Use only the supplied point and administrative location as inputs. Keep advertised asking prices
separate from confirmed transactions. Identify independently supported sale evidence explicitly.
Government guideline values are not market prices. A low-confidence indication is acceptable only
if limited credible evidence supports it. Do not invent values, sources, dates, transactions or
negotiation discounts. Report unavailable where credible evidence is absent. Keep the answer
readable in five clearly labelled sections and preserve source attribution.
Location: {"latitude":11.4471,"longitude":77.684,"locality":"Bhavani","taluk":"Bhavani","district":"Erode","state":"Tamil Nadu"}
```

## Display and validation criteria

A successful HTTP response or a model statement that it searched is insufficient. During direct display, inspect Google-provided search metadata, linked citation support and the associated Search Suggestions. A response with missing search evidence is unconfirmed. A response that cannot be shown with the required suggestions is unsuitable for the display pilot. Use the original answer and citations together and preserve provider-supplied suggestions and links. Only inspect the original material within the permitted use. [GenerateContent response fields](https://aistudio.google.com/api-reference/generate-content) · [Grounding attribution guide](https://aistudio.google.com/docs/google-search)

The requested validation criteria are exact location or named comparable nearby village, accurate land category, dated and price-supporting citations, and clear asking-price versus completed-sale provenance. A listing supports an asking observation only. A claimed sale needs independent transaction evidence. Under the published Search-grounding conditions, automated validation against citations and backend aggregation are outside this direct-display pilot. The existing `LandArea` conversions remain available for separately licensed observations, with 435.6 square feet per cent and 100 cents per acre.

| Location | Live test state |
| --- | --- |
| Bhavani, Erode | Initial pilot. Supplied pin and mocked reverse-geocoding flow verified. One live call attempted and rejected with HTTP 429. |
| Gobichettipalayam, Erode | Queued after the Bhavani pilot. Live coordinates not resolved. |
| Palani, Dindigul | Queued after the Bhavani pilot. Live coordinates not resolved for this test. |
| Sulur, Coimbatore | Queued after the Bhavani pilot. Live coordinates not resolved. |
| Saravanampatti, Coimbatore | Queued after the Bhavani pilot. Live coordinates not resolved. |

## Measurements

| Field | Actual live result |
| --- | --- |
| Requested model | `gemini-3-flash-preview` |
| Served model version | Unavailable. No generation result. |
| HTTP status and elapsed time | HTTP 429 `RESOURCE_EXHAUSTED`, 0.54 seconds |
| Search invocation | Unconfirmed. The request included `googleSearch`, and no grounding metadata was returned. |
| Numeric prices, citations and Search Suggestions | No candidate or numerical result for any category. |
| Token usage and actual cost | No usage or billing metadata returned. Actual charge unknown. |
| Estimated Standard Gemini API cost | USD 0.50 per million input text tokens and USD 3 per million output tokens including thinking. Published Search overage is USD 14 per 1,000 Search queries after the applicable allowance. The number of queries can exceed the number of Gemini calls. Account tier, remaining allowance and billing are unverified. A hypothetical 1,000 input tokens, 4,096 billable output tokens and three overage queries would be about USD 0.055, excluding geocoding and taxes. This example is neither a measured result nor a cost cap. |

The sanitized error contained no structured reason identifying the specific quota or project limit. The call was not retried. There was no grounded output to retain. [Gemini troubleshooting](https://aistudio.google.com/docs/troubleshooting)

[Gemini 3 Flash Preview pricing](https://aistudio.google.com/docs/pricing#gemini-3-flash-preview)

**Offline verification.** All 45 targeted .NET tests passed, including three isolated Bhavani cases for the Search tool payload, grounding-query metadata, supporting links, Search Suggestions and usage fields. The existing authorized-source adapter and unit-conversion fixtures passed in the same run. Both Google HTTP transports were mocked in the isolated cases. The fixture returned no prices. The mocked metadata and tokens are protocol checks only, and there were no provider errors to diagnose.

## Recommendation

Gemini Search grounding is a candidate for user-facing research with original citations and Search Suggestions. The live attempt reached Gemini, but the provider rejected it before returning an answer. Research quality remains unverified. Under the standard terms it is unsuitable as a data feed for GreenArt's numeric valuation engine. Keep the authorized-source path for calculated estimates. This is a provider access or quota failure, with no model-output evidence to justify switching to Claude.

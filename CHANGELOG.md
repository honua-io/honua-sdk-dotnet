# Changelog

All notable changes to the Honua .NET SDK will be documented in this file.

## [8.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v7.0.0...dotnet-sdk-v8.0.0) (2026-12-12)


### ⚠ BREAKING CHANGES

* remove Honua.Sdk.Studio package per ADR-0081 ([#724](https://github.com/honua-io/honua-sdk-dotnet/issues/724)) (#723)
* **studio:** read the server's Map and App wire names ([#722](https://github.com/honua-io/honua-sdk-dotnet/issues/722))
* **admin:** DatasetImportRequest.OverwriteExisting is replaced by optional DatasetImportLoadMode? LoadMode; retired IHonuaAdminManifestClient, IHonuaAdminMetadataClient, and their manifest/metadata-resource models are removed from Honua.Sdk.Admin.
* **admin,grpc,ogc:** IHonuaAdminLayersClient gains GetLayerPublishJobAsync; the UpdateLayerMetadataAsync layer parameter is renamed serviceLayerIndex.

### Features

* **field:** carry per-repeat-row evidence identity and attachment hash correlation ([#709](https://github.com/honua-io/honua-sdk-dotnet/issues/709)) ([35b19b1](https://github.com/honua-io/honua-sdk-dotnet/commit/35b19b166f25d48c146258d0e87cb191baadd625))
* **offline:** expose owner-scoped replica conflict receipt lookup ([#708](https://github.com/honua-io/honua-sdk-dotnet/issues/708)) ([c1474e7](https://github.com/honua-io/honua-sdk-dotnet/commit/c1474e736706e1939570fd7c336f5f2865ba03eb))
* remove Honua.Sdk.Studio package per ADR-0081 ([#724](https://github.com/honua-io/honua-sdk-dotnet/issues/724)) ([#723](https://github.com/honua-io/honua-sdk-dotnet/issues/723)) ([0ebe989](https://github.com/honua-io/honua-sdk-dotnet/commit/0ebe9899ed0bf24dcefeff2907e2e63016ac46ff))


### Bug Fixes

* **admin,grpc,ogc:** server contract parity, edit CRS, CRS84 axis order, queued publish, quickstart ([#707](https://github.com/honua-io/honua-sdk-dotnet/issues/707)) ([eabe792](https://github.com/honua-io/honua-sdk-dotnet/commit/eabe79212a5b8ff45fe07a0f74b727205aead955))
* **admin:** replace import OverwriteExisting with LoadMode and remove retired admin routes ([#711](https://github.com/honua-io/honua-sdk-dotnet/issues/711), [#712](https://github.com/honua-io/honua-sdk-dotnet/issues/712)) ([840c8f1](https://github.com/honua-io/honua-sdk-dotnet/commit/840c8f1fcb5ec05d7a388304441e01e862af7dee))
* **studio:** read the server's Map and App wire names ([#722](https://github.com/honua-io/honua-sdk-dotnet/issues/722)) ([7c2eb33](https://github.com/honua-io/honua-sdk-dotnet/commit/7c2eb33f4d227d65d3de27a9f221b5c47d53bb42))

## [7.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.4.0...dotnet-sdk-v7.0.0) (2026-12-06)


### ⚠ BREAKING CHANGES

* FeatureQueryBase.ObjectIds and the obsolete QueryRelatedRecordsRequest aliases are removed.
* remove committed certification evidence and ledger
* target net11.0 only

### refactor

* remove legacy shims, ticket comments and param/returns doc tags ([96edb35](https://github.com/honua-io/honua-sdk-dotnet/commit/96edb351bbaa5ff06656b029d93e558c521fd59c))


### build

* target net11.0 only ([154ab31](https://github.com/honua-io/honua-sdk-dotnet/commit/154ab316964ef9df1eb393b15d653d1b3fda9ce8))


### Features

* **auth,geofencing:** add actor session roles and geofence DX facade with local monitor ([#697](https://github.com/honua-io/honua-sdk-dotnet/issues/697)) ([1b8c616](https://github.com/honua-io/honua-sdk-dotnet/commit/1b8c616c1ee7af572da586052239b508149d17c2)), closes [#656](https://github.com/honua-io/honua-sdk-dotnet/issues/656) [#696](https://github.com/honua-io/honua-sdk-dotnet/issues/696)
* **field:** add algorithm-agile ML-DSA-65 and composite hybrid capture provenance ([#704](https://github.com/honua-io/honua-sdk-dotnet/issues/704)) ([cf5a125](https://github.com/honua-io/honua-sdk-dotnet/commit/cf5a1250364ec7136da834f9a5c64cc6eb2493ef))
* **ogc,odata,wfs:** add OData v4, OGC API Maps, WFS-T transactions, and Wave 2.5 edge-case tests ([#678](https://github.com/honua-io/honua-sdk-dotnet/issues/678)) ([7fd26f3](https://github.com/honua-io/honua-sdk-dotnet/commit/7fd26f3ea56af7ef52cb8910ee4c91087b1984f3))
* **scene,grpc:** consume canonical gRPC scene resolution and TileService delivery ([#312](https://github.com/honua-io/honua-sdk-dotnet/issues/312)) ([#703](https://github.com/honua-io/honua-sdk-dotnet/issues/703)) ([9c23867](https://github.com/honua-io/honua-sdk-dotnet/commit/9c2386703036df60d3d72d42ee7bb618975393fd))


### Bug Fixes

* **geoprocessing:** preserve declared coordinate frames in feature results ([#695](https://github.com/honua-io/honua-sdk-dotnet/issues/695)) ([a02e0ee](https://github.com/honua-io/honua-sdk-dotnet/commit/a02e0eef5a8b17a65636899ea8155aefbdefb87d))
* **grpc:** accept responses up to the server's 16 MiB default ([#688](https://github.com/honua-io/honua-sdk-dotnet/issues/688)) ([5f76e2d](https://github.com/honua-io/honua-sdk-dotnet/commit/5f76e2d7a38db018e9972424451f1bd3644ee75b))
* **grpc:** gRPC-Web transport, 16 MiB receive limit, truthful aggregate capabilities ([84024b9](https://github.com/honua-io/honua-sdk-dotnet/commit/84024b924d60d8de70f01218a81083aee3c04763))
* **grpc:** keep attribute encoding within the function budget ([#693](https://github.com/honua-io/honua-sdk-dotnet/issues/693)) ([2ba750a](https://github.com/honua-io/honua-sdk-dotnet/commit/2ba750a7e2bba29f9694a32cc1b07408b3654a00))
* **grpc:** own SDK-created gRPC-Web handlers and support cleartext gRPC-Web ([#687](https://github.com/honua-io/honua-sdk-dotnet/issues/687)) ([997fa47](https://github.com/honua-io/honua-sdk-dotnet/commit/997fa47ddab4e599beefe52b5ab953aa62f211b9))
* **grpc:** reach HTTPS deployments over gRPC-Web ([#687](https://github.com/honua-io/honua-sdk-dotnet/issues/687)) ([fc39e33](https://github.com/honua-io/honua-sdk-dotnet/commit/fc39e33d010bef7cbdae3fa8d110b35aa70c7699))
* **grpc:** read and write JSON field values ([#693](https://github.com/honua-io/honua-sdk-dotnet/issues/693)) ([836a51a](https://github.com/honua-io/honua-sdk-dotnet/commit/836a51ac1ef4cb395b3432aefd79eee0c1b9db85))
* **grpc:** read and write JSON field values ([#693](https://github.com/honua-io/honua-sdk-dotnet/issues/693)) ([0bd68a1](https://github.com/honua-io/honua-sdk-dotnet/commit/0bd68a19b800a67f9903d462dd1a22036ab7c2c0))
* **grpc:** split gateway facet check into filter and aggregate predicates ([#689](https://github.com/honua-io/honua-sdk-dotnet/issues/689)) ([3b28e65](https://github.com/honua-io/honua-sdk-dotnet/commit/3b28e6595f2d2be3969777f4a9625a187c580edc))
* **grpc:** stop advertising statistics and group-by over gRPC ([#689](https://github.com/honua-io/honua-sdk-dotnet/issues/689)) ([875c64c](https://github.com/honua-io/honua-sdk-dotnet/commit/875c64c0416a626c445cb6ed1aadbd6f39b895eb))
* **sdk,di,http,aot:** remediate P0/P1 audit findings, DI symmetry, bounded reads, and NativeAOT CI ([#677](https://github.com/honua-io/honua-sdk-dotnet/issues/677)) ([40a55b2](https://github.com/honua-io/honua-sdk-dotnet/commit/40a55b21d7e93b060600b82d448d9bf859881c5f))


### Documentation

* keep one-line summaries on public members and plain comments in tests ([d79197c](https://github.com/honua-io/honua-sdk-dotnet/commit/d79197c7d2c5e23fa2bdb9c0306215510df47886))


### Miscellaneous

* remove committed certification evidence and ledger ([01cd0af](https://github.com/honua-io/honua-sdk-dotnet/commit/01cd0af010fb6679659ee3448c497ce8fda6b95d))

## [6.4.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.3.0...dotnet-sdk-v6.4.0) (2026-12-03)


### Features

* **field:** upstream portable forms, measurement, migration, provenance, and export surfaces ([#674](https://github.com/honua-io/honua-sdk-dotnet/issues/674)) ([e52f85d](https://github.com/honua-io/honua-sdk-dotnet/commit/e52f85db81d6f8a7f013835c3d38be0ade353d37))

## [6.3.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.2.0...dotnet-sdk-v6.3.0) (2026-12-02)


### Features

* **field:** Stage and bind assigned inspection evidence ([#669](https://github.com/honua-io/honua-sdk-dotnet/issues/669)) ([5f2dfcf](https://github.com/honua-io/honua-sdk-dotnet/commit/5f2dfcfb3219691d0ee707e1dfafce913f9ba508))
* **offline:** support scoped replica updates and conflict receipts ([#668](https://github.com/honua-io/honua-sdk-dotnet/issues/668)) ([0479704](https://github.com/honua-io/honua-sdk-dotnet/commit/04797041cd7c50da9d02301327c4c153a5fcafe6))


### Bug Fixes

* **offline:** replay persisted merge patches and attachment metadata ([#665](https://github.com/honua-io/honua-sdk-dotnet/issues/665), [#666](https://github.com/honua-io/honua-sdk-dotnet/issues/666)) ([#671](https://github.com/honua-io/honua-sdk-dotnet/issues/671)) ([cf3acd6](https://github.com/honua-io/honua-sdk-dotnet/commit/cf3acd619b7ac26437b3b2ee8e88c7112f2c4e85))

## [6.2.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.1.0...dotnet-sdk-v6.2.0) (2026-12-01)


### Features

* **offline:** expose raw OGC patches and per-feature attachment queries ([#662](https://github.com/honua-io/honua-sdk-dotnet/issues/662)) ([34f1aac](https://github.com/honua-io/honua-sdk-dotnet/commit/34f1aac028f4dfd971001e411af86aa7d99dd9a5))


### Documentation

* **sdk:** add Wave 2 and Wave 2.5 guides and runnable console samples ([#660](https://github.com/honua-io/honua-sdk-dotnet/issues/660)) ([d3fb445](https://github.com/honua-io/honua-sdk-dotnet/commit/d3fb445ed5407d387d198119aa89db31fbdb05fa))

## [6.1.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.0.1...dotnet-sdk-v6.1.0) (2026-12-01)


### Features

* **sdk:** add Branch Versioning, Terrain, VectorTileServer, and Admin Alerts/Webhooks/Schedules ([#653](https://github.com/honua-io/honua-sdk-dotnet/issues/653)) ([b96720c](https://github.com/honua-io/honua-sdk-dotnet/commit/b96720cfe00c67a492099f776b80b081c4badc8b))
* **sdk:** add PMTiles, Zarr, FlatGeobuf/GeoParquet, MapServer, WMS/WMTS, and MCP client ([#655](https://github.com/honua-io/honua-sdk-dotnet/issues/655)) ([44da2c4](https://github.com/honua-io/honua-sdk-dotnet/commit/44da2c45700648eb651593ca7d4ab5dd98743942))


### Bug Fixes

* **sdk:** polish Wave 2 DI, umbrella wiring, AI tool semantics, and canonical aliases ([#652](https://github.com/honua-io/honua-sdk-dotnet/issues/652)) ([0d93b6b](https://github.com/honua-io/honua-sdk-dotnet/commit/0d93b6b5241d41ea4e86cc352e080ed6e6775241))

## [6.0.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v6.0.0...dotnet-sdk-v6.0.1) (2026-12-01)


### Bug Fixes

* **release:** update publish smoke test for 6.0 QueryFeaturesRequest ([#645](https://github.com/honua-io/honua-sdk-dotnet/issues/645)) ([c58cd7c](https://github.com/honua-io/honua-sdk-dotnet/commit/c58cd7c055b295c8f81114403f912b51270db7c4))

## [6.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.4.1...dotnet-sdk-v6.0.0) (2026-12-01)


### ⚠ BREAKING CHANGES

* **sdk:** Honua .NET SDK 6.0.0 flips ApplyEditsRequest.RollbackOnFailure and ApplyServiceEditsRequest.RollbackOnFailure defaults to true, flips HonuaSdkOptions.UseWfs default to false, renames Honua-native query request properties (OutFields -> Fields, ObjectIds -> Ids, ReturnGeometry -> IncludeGeometry, OutSr -> OutputCrs, ResultOffset -> Offset, ResultRecordCount -> Limit), removes obsolete protobuf conversion types and Geospatial.Grpc from Honua.Sdk.Geometry, and consolidates authenticated client options under HonuaAuthenticatedClientOptionsBase.

### Features

* **admin,geoservices:** add multi-format dataset import/export, static map, and printing clients ([#639](https://github.com/honua-io/honua-sdk-dotnet/issues/639)) ([935acde](https://github.com/honua-io/honua-sdk-dotnet/commit/935acde3ae1bafc496a43405040d5c4a8a828a87))
* **ogc-features:** add real-time WebSocket feature stream and temporal history clients ([#638](https://github.com/honua-io/honua-sdk-dotnet/issues/638)) ([afaaf8f](https://github.com/honua-io/honua-sdk-dotnet/commit/afaaf8ff3eb67964dbea48e1383112433db4be7d))
* **ogc,geoservices,processes,routing:** add H3 queries, top-12 fluent GP extensions, and OD cost matrix ([#636](https://github.com/honua-io/honua-sdk-dotnet/issues/636)) ([f4946b4](https://github.com/honua-io/honua-sdk-dotnet/commit/f4946b4e55d545d46f12c138ab964317002325f3))
* **sdk,di,grpc,ai,offline,cog:** add unified HonuaClient, DI options validation, native AI wiring, shared gRPC channel, and AddHonuaOffline ([#640](https://github.com/honua-io/honua-sdk-dotnet/issues/640)) ([f3f31ab](https://github.com/honua-io/honua-sdk-dotnet/commit/f3f31abc7d261d554caf52d9703bc94831d7be1c))


### Bug Fixes

* **core,grpc,di,cli,docs:** harden receipt redaction, remove AOT reflection, fix DI/CLI bugs, and reconcile docs/capabilities ([#635](https://github.com/honua-io/honua-sdk-dotnet/issues/635)) ([c158dc4](https://github.com/honua-io/honua-sdk-dotnet/commit/c158dc46c0588a983410588817775de1cb469e98))


### Documentation

* **sdk:** add 6.0.0 breaking-change migration notes ([#643](https://github.com/honua-io/honua-sdk-dotnet/issues/643)) ([5cf42f8](https://github.com/honua-io/honua-sdk-dotnet/commit/5cf42f8e8bfd18ba41f73b3f848c93a9547ea37c))

## [5.4.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.4.0...dotnet-sdk-v5.4.1) (2026-11-30)


### Bug Fixes

* **ai:** fail closed on null TargetOrigin, block RFC 6890 IPs, and add value redaction ([#631](https://github.com/honua-io/honua-sdk-dotnet/issues/631)) ([74a814c](https://github.com/honua-io/honua-sdk-dotnet/commit/74a814c2783b19dfdcdafd5314dd20d907b08060))
* **cli,contracts:** multi-target CLI with AOT JSON, refresh 5.4.0 coverage and PublicAPI baselines ([#634](https://github.com/honua-io/honua-sdk-dotnet/issues/634)) ([498cb97](https://github.com/honua-io/honua-sdk-dotnet/commit/498cb9766a8b0310b31a4eac1ac8492d1a300ccf))
* **cog,arrow,offline,grpc,geoservices,admin:** enforce stream/tile bounds, raster budget parity, DI safety, and WASM handler defaults ([#633](https://github.com/honua-io/honua-sdk-dotnet/issues/633)) ([b467e3f](https://github.com/honua-io/honua-sdk-dotnet/commit/b467e3f2d96e4ecfb0ba44650e4fe060bee3277e))
* **http,offline,scenes,spec,grpc:** harden transport catches, SSE timeout, bounds, OTel, and receipts ([#630](https://github.com/honua-io/honua-sdk-dotnet/issues/630)) ([2eb66f1](https://github.com/honua-io/honua-sdk-dotnet/commit/2eb66f113167831427f61a7646d7fcc13d4dde23))
* **processes:** align fluent GP buffer, dissolve, and overlay wire dispatch with server catalog ([#629](https://github.com/honua-io/honua-sdk-dotnet/issues/629)) ([bc8d90d](https://github.com/honua-io/honua-sdk-dotnet/commit/bc8d90d222bed130a71be38192f88511e424efca))

## [5.4.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.3.0...dotnet-sdk-v5.4.0) (2026-11-30)


### Features

* **cog,ai,auth:** add Honua.Sdk.Cog, Honua.Sdk.AI, and shared actor session client ([#622](https://github.com/honua-io/honua-sdk-dotnet/issues/622)) ([20779ae](https://github.com/honua-io/honua-sdk-dotnet/commit/20779ae2f85b11f90bfb40ecaa43dcd9da21dab9))
* **sdk:** add AOT-safe QueryAsync&lt;T&gt;, Honua.Sdk.Arrow, fluent typed GP chains, and replica streaming ([#620](https://github.com/honua-io/honua-sdk-dotnet/issues/620)) ([5831bff](https://github.com/honua-io/honua-sdk-dotnet/commit/5831bfff5f7e4681a067794a44cc4b3dfddb7764))
* **sdk:** multi-target net10.0 LTS, keyed DI front door, and scene/portal fixes ([#621](https://github.com/honua-io/honua-sdk-dotnet/issues/621)) ([9d276e0](https://github.com/honua-io/honua-sdk-dotnet/commit/9d276e0312ef8dfb3296501a78c556ef5a9cafa2))
* uniform FailureReceipt, raster promotion hints, OTel instrumentation, and coverage honesty ([#619](https://github.com/honua-io/honua-sdk-dotnet/issues/619)) ([340d7ee](https://github.com/honua-io/honua-sdk-dotnet/commit/340d7eeb0522e3f914d49ad46a0602e40440e75b))

## [5.3.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.2.0...dotnet-sdk-v5.3.0) (2026-11-30)


### Features

* **admin:** add ops client for operate status, findings, autonomy, proposals, and events ([#611](https://github.com/honua-io/honua-sdk-dotnet/issues/611)) ([a96b06d](https://github.com/honua-io/honua-sdk-dotnet/commit/a96b06d4aed357949b1ff494061edfccd9f804ee))
* **coverages:** add Honua.Sdk.Coverages OGC API Coverages and WCS 2.0 client ([#616](https://github.com/honua-io/honua-sdk-dotnet/issues/616)) ([04e61ac](https://github.com/honua-io/honua-sdk-dotnet/commit/04e61ac1073189077eb05549be902a507886297a))
* **field:** verify asset request notes on submission and replay ([#617](https://github.com/honua-io/honua-sdk-dotnet/issues/617)) ([863f540](https://github.com/honua-io/honua-sdk-dotnet/commit/863f5404ef198de85f486245b79163dcd93cb34a))
* **geoservices:** add Portal facade repoint client ([#614](https://github.com/honua-io/honua-sdk-dotnet/issues/614)) ([497e14c](https://github.com/honua-io/honua-sdk-dotnet/commit/497e14cbdcf907d8b9870bbd9a5ed69fa57129ad))
* **grpc:** add typed checkpointed replica page clients ([#610](https://github.com/honua-io/honua-sdk-dotnet/issues/610)) ([bfa1336](https://github.com/honua-io/honua-sdk-dotnet/commit/bfa1336aa90617aaba710db1ae42f479b96785e5))
* **grpc:** carry durable replay keys on typed feature edits ([99b995d](https://github.com/honua-io/honua-sdk-dotnet/commit/99b995d35dbe93997868d63239f9a1aa4e31897a))
* **grpc:** move GrpcGeometryConverter into Honua.Sdk.Grpc and deprecate Geometry copy ([#613](https://github.com/honua-io/honua-sdk-dotnet/issues/613)) ([d04d6f5](https://github.com/honua-io/honua-sdk-dotnet/commit/d04d6f5247bf8c3494140de14c0e48cae11d48da))
* **offline:** replay journaled feature edits through keyed Geo gRPC ([be3c6bc](https://github.com/honua-io/honua-sdk-dotnet/commit/be3c6bc51a62c49961e8a5bf0d564ff534bb7f41))
* **ogc-features:** add documented stream-only Parquet and Arrow support ([#612](https://github.com/honua-io/honua-sdk-dotnet/issues/612)) ([a12e102](https://github.com/honua-io/honua-sdk-dotnet/commit/a12e1021cc8ff9edce0ceae9bb7148a346c5c037))
* **scenes:** consume canonical discovery and access-session contracts ([#615](https://github.com/honua-io/honua-sdk-dotnet/issues/615)) ([e4f533b](https://github.com/honua-io/honua-sdk-dotnet/commit/e4f533bb268d9668bc91b575d6655f048d8f9796))

## [5.2.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.1.0...dotnet-sdk-v5.2.0) (2026-11-27)


### Features

* **field:** add a published form submission client ([#597](https://github.com/honua-io/honua-sdk-dotnet/issues/597)) ([04d7d4e](https://github.com/honua-io/honua-sdk-dotnet/commit/04d7d4e8434908f9b01d6e038f1a817ae039c4f5))
* **field:** add a scoped assigned work-task client ([af427e1](https://github.com/honua-io/honua-sdk-dotnet/commit/af427e1388fea45104cb2b26c4f172c8ba7a37bc))
* **field:** add typed asset-linked work requests ([d0238a1](https://github.com/honua-io/honua-sdk-dotnet/commit/d0238a124a3d68bc9d5bf961f2535cf91040ac8b))
* **field:** evaluate XLSForm choices, literals and operators in the SDK ([#603](https://github.com/honua-io/honua-sdk-dotnet/issues/603)) ([8556211](https://github.com/honua-io/honua-sdk-dotnet/commit/855621193ab011d0c31dcb492469abe7d2cd2f69))
* **geoservices:** opt in to GlobalID feature edits ([#601](https://github.com/honua-io/honua-sdk-dotnet/issues/601)) ([7048674](https://github.com/honua-io/honua-sdk-dotnet/commit/7048674515d7d19e160b25d04c8c3411c56fb8ee))


### Bug Fixes

* **field:** name asset request wire fields explicitly ([ca3f516](https://github.com/honua-io/honua-sdk-dotnet/commit/ca3f516ab9c3dc24bdd9bc96a39b336c98ecc3df))
* **offline:** match the API baseline default value format ([cb32245](https://github.com/honua-io/honua-sdk-dotnet/commit/cb32245be8608a043e5f522846423ca3ce5103d0))
* **offline:** register scalar-cursor replicas in per-replica mode ([#598](https://github.com/honua-io/honua-sdk-dotnet/issues/598)) ([002df36](https://github.com/honua-io/honua-sdk-dotnet/commit/002df3623e3ea6b8a2a53f0e0846b28e5bec22a3))
* **offline:** retain successful edit receipts in the journal ([186d403](https://github.com/honua-io/honua-sdk-dotnet/commit/186d403f3189fa5e5e768db248f27eb8844b2b1c))
* **offline:** retain successful edit receipts in the journal ([850e9cf](https://github.com/honua-io/honua-sdk-dotnet/commit/850e9cf1a865275833dbbd4c7321177c5227fd61))
* **sdk:** enable AOT/trim compatibility and harden GeoServices retry and auth refresh ([#592](https://github.com/honua-io/honua-sdk-dotnet/issues/592)) ([df1be65](https://github.com/honua-io/honua-sdk-dotnet/commit/df1be65652d54759789f661a2786b9472fcef773))

## [5.1.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.0.1...dotnet-sdk-v5.1.0) (2026-11-23)


### Features

* **cli:** import and export XLSForm workbooks ([#570](https://github.com/honua-io/honua-sdk-dotnet/issues/570)) ([828d8dd](https://github.com/honua-io/honua-sdk-dotnet/commit/828d8dd882f683fcfc5d9972481b5e6090ef3eac)), closes [#564](https://github.com/honua-io/honua-sdk-dotnet/issues/564)
* **sdk:** add gRPC v1 feature/admin parity and harden path, credential, 3D geometry, and pagination safety ([#578](https://github.com/honua-io/honua-sdk-dotnet/issues/578)) ([ca04397](https://github.com/honua-io/honua-sdk-dotnet/commit/ca04397608f86e352387ed433b7e38a30ee423c2))


### Bug Fixes

* **admin:** read the publish reply's storageLayerId ([#566](https://github.com/honua-io/honua-sdk-dotnet/issues/566)) ([bd16ca6](https://github.com/honua-io/honua-sdk-dotnet/commit/bd16ca68bb37b35d2e67c038a2b72d269a01f7f9))
* **certification:** pin the current release catalog and retain the consumer's digests helper ([#574](https://github.com/honua-io/honua-sdk-dotnet/issues/574)) ([e959224](https://github.com/honua-io/honua-sdk-dotnet/commit/e95922412c881c913d51efe703b603a0dfab8f4c))
* **ci:** advance certification server pin to the published manifest ([#568](https://github.com/honua-io/honua-sdk-dotnet/issues/568)) ([4873ea7](https://github.com/honua-io/honua-sdk-dotnet/commit/4873ea726b68bfc1c36a83072c88681af540158a))
* **ci:** advance certification server pin to the published manifest ([#575](https://github.com/honua-io/honua-sdk-dotnet/issues/575)) ([e4a5f5f](https://github.com/honua-io/honua-sdk-dotnet/commit/e4a5f5fd9401db28bf99b4ab820f7313f85de529))
* **ci:** dispatch pin-follow certification on the pin branch ([#572](https://github.com/honua-io/honua-sdk-dotnet/issues/572)) ([f23ddad](https://github.com/honua-io/honua-sdk-dotnet/commit/f23ddad6a9cda12a20fc0232d27ba6d7f76375fc))
* **ci:** open the certification pin pull request with the app token ([#576](https://github.com/honua-io/honua-sdk-dotnet/issues/576)) ([a14b8cc](https://github.com/honua-io/honua-sdk-dotnet/commit/a14b8ccf9e8a85139c7c28dd66a435393ebd517b))
* **docs:** repair published guide and install links ([#581](https://github.com/honua-io/honua-sdk-dotnet/issues/581)) ([ecf88a0](https://github.com/honua-io/honua-sdk-dotnet/commit/ecf88a09b35a6089c2f1bfed3cb4969530dd7b0f))
* **docs:** wrap long API links in narrow guides ([#583](https://github.com/honua-io/honua-sdk-dotnet/issues/583)) ([365ddde](https://github.com/honua-io/honua-sdk-dotnet/commit/365ddde936505537594035f77bda85c4754aceaf))


### Documentation

* label private planning references ([#584](https://github.com/honua-io/honua-sdk-dotnet/issues/584)) ([#585](https://github.com/honua-io/honua-sdk-dotnet/issues/585)) ([b43e0e0](https://github.com/honua-io/honua-sdk-dotnet/commit/b43e0e015d2f6a4644498033bf15743020793b4a))

## [5.0.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v5.0.0...dotnet-sdk-v5.0.1) (2026-11-16)


### Bug Fixes

* **release:** bind SBOM identity to package version ([#559](https://github.com/honua-io/honua-sdk-dotnet/issues/559)) ([#560](https://github.com/honua-io/honua-sdk-dotnet/issues/560)) ([118e3fa](https://github.com/honua-io/honua-sdk-dotnet/commit/118e3fa89b663b000537f6dabefb37e07d56f293))
* **release:** validate SBOM graphs against packed dependencies ([#562](https://github.com/honua-io/honua-sdk-dotnet/issues/562)) ([#563](https://github.com/honua-io/honua-sdk-dotnet/issues/563)) ([497ab7a](https://github.com/honua-io/honua-sdk-dotnet/commit/497ab7a3ea51671026f98a7b104331c9ba4a724a))

## [5.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v4.0.0...dotnet-sdk-v5.0.0) (2026-11-16)


### ⚠ BREAKING CHANGES

* finish Studio content vocabulary migration ([#506](https://github.com/honua-io/honua-sdk-dotnet/issues/506)) (#558)

### Features

* **field:** add shared XLSForm workbook conversion ([#556](https://github.com/honua-io/honua-sdk-dotnet/issues/556)) ([b0603aa](https://github.com/honua-io/honua-sdk-dotnet/commit/b0603aa40e96cdec17a66169f01826b0bec45b96))


### Bug Fixes

* finish Studio content vocabulary migration ([#506](https://github.com/honua-io/honua-sdk-dotnet/issues/506)) ([#558](https://github.com/honua-io/honua-sdk-dotnet/issues/558)) ([0c5329b](https://github.com/honua-io/honua-sdk-dotnet/commit/0c5329b5f9e22fbbc295b14abcfac9073afb2a8e))

## [4.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v3.0.1...dotnet-sdk-v4.0.0) (2026-11-16)


### ⚠ BREAKING CHANGES

* Honua.Sdk packages and the CLI require .NET 11. .NET 10 consumers must upgrade before adopting the next major release.
* **studio:** renamed public API with no aliases. Honua.Sdk.Studio: CapabilityManifest.HasPackageFamily -> SupportsContentKind, IHonuaStudioPackageClient.GetContentItemPointersAsync and HonuaStudioPackageClient.GetContentItemPointersAsync -> GetContentPointersAsync. Honua.Sdk.Abstractions: HonuaAnalysisResultPackage.MapPackageId -> MapId, HonuaAnalysisResultPackage.AppPackageId -> AppId, HonuaMapEmbedSection.MapPackageUri -> MapUri. JSON field names are unchanged.
* renamed public API with no aliases. Honua.Sdk.GeoServices: ArcGisServiceRoot -> GeoServicesServiceRoot, ArcGisServiceType -> GeoServicesServiceType, ArcGisCredentialMode -> GeoServicesCredentialMode, ArcGisSourceCredential -> GeoServicesSourceCredential, ArcGisSourceCredentialHandler -> GeoServicesSourceCredentialHandler. Honua.Sdk.Geometry: EsriJsonVectorPayloadReader -> GeoServicesJsonVectorPayloadReader, VectorPayloadFormat.EsriJson and FeatureGeometryFormat.EsriJson -> GeoServicesJson. The default migration sourceKind is geoservices-rest. Requires a Honua Server build that includes the GeoServices REST migration API rename.
* **geoservices:** ArcGIS source credentials (Token, Bearer or provider modes) are no longer sent over plain http:// to non-loopback hosts; such requests throw InvalidOperationException, and a plain-HTTP non-loopback SourceBaseAddress throws HonuaConfigurationException at construction. Credentials are also no longer attached to requests outside the source origin, and the default inner handler no longer follows redirects. Use an https:// source (or a loopback host for local development) and set SourceBaseAddress.

### build

* require .NET 11 throughout the SDK ([#554](https://github.com/honua-io/honua-sdk-dotnet/issues/554)) ([9ed54a6](https://github.com/honua-io/honua-sdk-dotnet/commit/9ed54a6b32c129dcf659eba27e1f91af7aa3a109))


### Features

* .NET SDK sample app and staging integration test suite (#honua-sdk-dotnet-3) ([1d519b0](https://github.com/honua-io/honua-sdk-dotnet/commit/1d519b0b928bfb5626cc1c9af466d9a07abeaad8))
* .NET SDK: Console Studio package clients and validation responses ([#169](https://github.com/honua-io/honua-sdk-dotnet/issues/169)) ([#170](https://github.com/honua-io/honua-sdk-dotnet/issues/170)) ([28917d8](https://github.com/honua-io/honua-sdk-dotnet/commit/28917d8001dae6e5a1d2ae8cab260f2dfcf98394))
* **abstractions:** migrate provider-neutral request DTOs from honua-mobile ([#152](https://github.com/honua-io/honua-sdk-dotnet/issues/152)) ([890e1ee](https://github.com/honua-io/honua-sdk-dotnet/commit/890e1eefb5b152e7460ec7497f7a57d37d5e823e))
* add .NET compatibility baseline ([#14](https://github.com/honua-io/honua-sdk-dotnet/issues/14)) ([#17](https://github.com/honua-io/honua-sdk-dotnet/issues/17)) ([b71c696](https://github.com/honua-io/honua-sdk-dotnet/commit/b71c696d483c8b322cd46ecf1acf67a4429f7cdf))
* add .NET demo suite scaffold ([2e43860](https://github.com/honua-io/honua-sdk-dotnet/commit/2e4386077ccbffc3d2ed1ad92ebdf85a465a94a9))
* add advanced editing rule contracts ([#123](https://github.com/honua-io/honua-sdk-dotnet/issues/123)) ([c5c3256](https://github.com/honua-io/honua-sdk-dotnet/commit/c5c32567063d5a20fcc22ae1cdaf175796e8a135))
* add catalog discovery client ([#110](https://github.com/honua-io/honua-sdk-dotnet/issues/110)) ([b988c82](https://github.com/honua-io/honua-sdk-dotnet/commit/b988c8212a9ad04a0819c4454f4c932e5947c8ac))
* add feature rest parity knobs ([5d2c54c](https://github.com/honua-io/honua-sdk-dotnet/commit/5d2c54c57047caf723bfbc9b50a923471b27ba1d))
* add feature REST parity knobs ([e2e82da](https://github.com/honua-io/honua-sdk-dotnet/commit/e2e82da0afc0152b9a9c3c811eaea33adfeac16a))
* add feature stream contracts ([#111](https://github.com/honua-io/honua-sdk-dotnet/issues/111)) ([6b6e90a](https://github.com/honua-io/honua-sdk-dotnet/commit/6b6e90a692005f86d869d4c9b4c92a338fd48b2a))
* add field workflow SDK package ([#103](https://github.com/honua-io/honua-sdk-dotnet/issues/103)) ([83f2f35](https://github.com/honua-io/honua-sdk-dotnet/commit/83f2f35e990fc0d54ba71af6c70a6c49779b42dd))
* add host-neutral geofence evaluation ([#118](https://github.com/honua-io/honua-sdk-dotnet/issues/118)) ([f5e95b8](https://github.com/honua-io/honua-sdk-dotnet/commit/f5e95b8f6eec73dc71b1d6c9f71a1e02ed560fbb))
* add host-neutral plugin contracts ([#116](https://github.com/honua-io/honua-sdk-dotnet/issues/116)) ([2513c2c](https://github.com/honua-io/honua-sdk-dotnet/commit/2513c2ce9bd90f59fae6d3d56a8b7832b47dbab1))
* add HTTP retry with resilience handler for Admin and Geocoding clients ([546f221](https://github.com/honua-io/honua-sdk-dotnet/commit/546f22110050cb06fb659cea765e9cc4a5bd3df1))
* add observability and deploy control endpoints to admin client ([6dd0cdf](https://github.com/honua-io/honua-sdk-dotnet/commit/6dd0cdf4785f68e8445b2636452ce876aa1f5a42))
* add observability and deploy control endpoints to admin client ([02c4e04](https://github.com/honua-io/honua-sdk-dotnet/commit/02c4e04782fafa46a7fe0fd0e9c5153495c296be))
* add OGC API Records client ([#148](https://github.com/honua-io/honua-sdk-dotnet/issues/148)) ([59db134](https://github.com/honua-io/honua-sdk-dotnet/commit/59db1346cb793ceeac075a3e8dcb7767a7c0c88a))
* add OGC merge patch edit contracts ([#112](https://github.com/honua-io/honua-sdk-dotnet/issues/112)) ([0594ed3](https://github.com/honua-io/honua-sdk-dotnet/commit/0594ed32574a419c66cad53f2a8df88aaa8fd2ac))
* add planar geometry analysis helpers ([#114](https://github.com/honua-io/honua-sdk-dotnet/issues/114)) ([134f954](https://github.com/honua-io/honua-sdk-dotnet/commit/134f954cae4837e716faf84e85319860571438ae))
* add production auth provider hooks ([f1f6a3a](https://github.com/honua-io/honua-sdk-dotnet/commit/f1f6a3a8f2a149911576df27a3ccc3806ebd187d))
* add production auth provider hooks ([64c3d0f](https://github.com/honua-io/honua-sdk-dotnet/commit/64c3d0f2e857934f202de79596c6aa319931a116))
* add raster elevation enrichment contracts ([#125](https://github.com/honua-io/honua-sdk-dotnet/issues/125)) ([cf3a7e3](https://github.com/honua-io/honua-sdk-dotnet/commit/cf3a7e3ec843e47d4c5a1c5bd196a505837d3a10))
* add scene metadata SDK package ([c9e8459](https://github.com/honua-io/honua-sdk-dotnet/commit/c9e8459ca4e99be75fe78ed43802c8251226e4c2))
* add SDK geometry core ([3a39fdc](https://github.com/honua-io/honua-sdk-dotnet/commit/3a39fdc9c40d1a958bfd451612693d2fcfa920d6))
* add spec workspace SDK contracts ([075cffe](https://github.com/honua-io/honua-sdk-dotnet/commit/075cffe09a5995a4605fbf1d904b11a82013e09f))
* add STAC catalog client ([#150](https://github.com/honua-io/honua-sdk-dotnet/issues/150)) ([223b1ab](https://github.com/honua-io/honua-sdk-dotnet/commit/223b1abdf86ade23efbbf35d54d40deabc8e98d8))
* add styleId-keyed OGC styles client ([#184](https://github.com/honua-io/honua-sdk-dotnet/issues/184)) ([#187](https://github.com/honua-io/honua-sdk-dotnet/issues/187)) ([175ab77](https://github.com/honua-io/honua-sdk-dotnet/commit/175ab77c85cf90f0890a1f392f575ab970da39e1))
* add utility network trace contracts ([#121](https://github.com/honua-io/honua-sdk-dotnet/issues/121)) ([006c34c](https://github.com/honua-io/honua-sdk-dotnet/commit/006c34ce3017c30dfab7bbaeec6f316c6f6c7a53))
* **admin,geoservices:** raster import client and vector error-envelope guard ([#249](https://github.com/honua-io/honua-sdk-dotnet/issues/249)) ([ad35d40](https://github.com/honua-io/honua-sdk-dotnet/commit/ad35d4022b08e2593751469dbef892ec2eeaf65b))
* **admin:** expose API-key management contracts ([c5fe9d9](https://github.com/honua-io/honua-sdk-dotnet/commit/c5fe9d9e20852b336df76087ad7786371d79e8e6))
* **admin:** expose API-key management contracts ([#530](https://github.com/honua-io/honua-sdk-dotnet/issues/530)) ([5b747f2](https://github.com/honua-io/honua-sdk-dotnet/commit/5b747f2271107d43c7fed368c8e3d816147816c9))
* **admin:** manage Folders and accept compatible nightly servers ([#511](https://github.com/honua-io/honua-sdk-dotnet/issues/511)) ([9a73f61](https://github.com/honua-io/honua-sdk-dotnet/commit/9a73f6143375ca32fbe3f056dd508f985574929e))
* **admin:** page the service and layer lists ([#497](https://github.com/honua-io/honua-sdk-dotnet/issues/497)) ([7fd7990](https://github.com/honua-io/honua-sdk-dotnet/commit/7fd7990d4dbc34a7168f6f5e1e94f53f8b44aafe))
* **admin:** surface migration fidelity verdicts ([#447](https://github.com/honua-io/honua-sdk-dotnet/issues/447)) ([e417b19](https://github.com/honua-io/honua-sdk-dotnet/commit/e417b19f334715a2940a38d3fef36e5862e00129))
* **admin:** typed GeoServices/migration import lifecycle client ([#342](https://github.com/honua-io/honua-sdk-dotnet/issues/342)) ([9af4d40](https://github.com/honua-io/honua-sdk-dotnet/commit/9af4d40259084056e6c903791bb48c0c1cea3234))
* **cli:** add support-safe doctor bundles ([#258](https://github.com/honua-io/honua-sdk-dotnet/issues/258)) ([#269](https://github.com/honua-io/honua-sdk-dotnet/issues/269)) ([4de2e19](https://github.com/honua-io/honua-sdk-dotnet/commit/4de2e1979b0113a16875a06273b25704f3b8fd66))
* complete admin contract gap coverage ([7cd992d](https://github.com/honua-io/honua-sdk-dotnet/commit/7cd992d83249e568adeaabb42a23c0bff4390f4a))
* complete admin contract gap coverage ([445362e](https://github.com/honua-io/honua-sdk-dotnet/commit/445362ec5db9db9d92a41264226c778fa05230f0))
* complete Phase 0 Epic [#402](https://github.com/honua-io/honua-sdk-dotnet/issues/402) - Mobile parity+innovation spec and contract freeze ([376b3ba](https://github.com/honua-io/honua-sdk-dotnet/commit/376b3ba9c2dc3c2c8453e6c441492526b5afd690))
* Console .NET client contracts for Blazor Web and MAUI hosts ([#166](https://github.com/honua-io/honua-sdk-dotnet/issues/166)) ([62fdcb6](https://github.com/honua-io/honua-sdk-dotnet/commit/62fdcb65e1403e6679a7b9250b4bb3b41a2b09db))
* **console-share:** add open-data (DCAT/STAC) SDK client; FeatureServer Multi* edit-projection tests ([#216](https://github.com/honua-io/honua-sdk-dotnet/issues/216)) ([5a96cba](https://github.com/honua-io/honua-sdk-dotnet/commit/5a96cba79373b8802f65a2a427e8fba9782c228f))
* **coverage:** enforce entrypoint source-truth in sdk-coverage drift gate ([#282](https://github.com/honua-io/honua-sdk-dotnet/issues/282)) ([9cd511c](https://github.com/honua-io/honua-sdk-dotnet/commit/9cd511c913f18876e933848f162e762887886a57))
* **coverage:** sdk-coverage.v1.json per-capability coverage snapshot ([#273](https://github.com/honua-io/honua-sdk-dotnet/issues/273)) ([#274](https://github.com/honua-io/honua-sdk-dotnet/issues/274)) ([677372e](https://github.com/honua-io/honua-sdk-dotnet/commit/677372ebfad2908e375a5853e91db592d791d56b))
* Demo: admin bootstrap console and gRPC verification flow for .NET SDK ([#23](https://github.com/honua-io/honua-sdk-dotnet/issues/23)) ([19c6771](https://github.com/honua-io/honua-sdk-dotnet/commit/19c67713ba58dbefcaf5e836bc8260ce0dce32ea))
* **dotnet:** add featureserver and ogc features clients ([b6ade48](https://github.com/honua-io/honua-sdk-dotnet/commit/b6ade48cf3e4f9619a534006ad4bb04576d76ad1))
* enhanced gRPC capabilities for mobile SDK integration ([0bb1efa](https://github.com/honua-io/honua-sdk-dotnet/commit/0bb1efa062f4afa4b40e9200144caf26e28c5eb1)), closes [#359](https://github.com/honua-io/honua-sdk-dotnet/issues/359)
* **errors:** expose terminal failure receipts ([#333](https://github.com/honua-io/honua-sdk-dotnet/issues/333)) ([#335](https://github.com/honua-io/honua-sdk-dotnet/issues/335)) ([d92efe9](https://github.com/honua-io/honua-sdk-dotnet/commit/d92efe92c1a6c8b8542aff7ab486d9391cdd8b07))
* expand geocoding parity ([1f7b449](https://github.com/honua-io/honua-sdk-dotnet/commit/1f7b449e00527f1f5b5a4fe1a64fff9e76df1948))
* expand geocoding parity ([0472d63](https://github.com/honua-io/honua-sdk-dotnet/commit/0472d63367fbba2439236dc4710a1cf317d8e077))
* expose grpc transport converter fixtures ([8397c7c](https://github.com/honua-io/honua-sdk-dotnet/commit/8397c7cf43a90e2362e8afcca79354a415e5bb3a))
* **forms:** real expression engine for calculated, constraint, and relevance fields ([#189](https://github.com/honua-io/honua-sdk-dotnet/issues/189)) ([50eb982](https://github.com/honua-io/honua-sdk-dotnet/commit/50eb982e7772cdc066818627d6e1a49d87e16e3c))
* **geometry:** add GeographicBoundingBox WGS84 primitive ([#151](https://github.com/honua-io/honua-sdk-dotnet/issues/151)) ([cd0e066](https://github.com/honua-io/honua-sdk-dotnet/commit/cd0e066af630bf57cab761790d25dc803d0d8ede))
* **geometry:** NTS-native feature geometry and client-side reprojection ([#218](https://github.com/honua-io/honua-sdk-dotnet/issues/218)) ([9978a71](https://github.com/honua-io/honua-sdk-dotnet/commit/9978a7102a3e82001042ab7e17b2a27804e0b016))
* **geoservices:** address arbitrary ArcGIS source roots and bound source bodies ([#376](https://github.com/honua-io/honua-sdk-dotnet/issues/376)) ([40cb193](https://github.com/honua-io/honua-sdk-dotnet/commit/40cb1938a267a8cfba5dcdbb6152544e55871440))
* **geoservices:** certify lossless ArcGIS source import on the 2026.1 candidate ([#372](https://github.com/honua-io/honua-sdk-dotnet/issues/372)) ([efaa836](https://github.com/honua-io/honua-sdk-dotnet/commit/efaa83644f1013e01aa59a28f0e1f1c6d52222b8))
* **geoservices:** close source-client fidelity and completeness gaps for ArcGIS import ([#343](https://github.com/honua-io/honua-sdk-dotnet/issues/343)) ([0d2a5ea](https://github.com/honua-io/honua-sdk-dotnet/commit/0d2a5ea8d7859ea670fab49e69d1f8d2a09d7524))
* **geoservices:** expose explicit true-curve query requests ([#434](https://github.com/honua-io/honua-sdk-dotnet/issues/434)) ([fee0ff7](https://github.com/honua-io/honua-sdk-dotnet/commit/fee0ff7c7b21b79bfa7157b13301dd0fe81d165f))
* **geoservices:** preserve raw source metadata through bounded SDK reads ([#389](https://github.com/honua-io/honua-sdk-dotnet/issues/389)) ([c9d31fd](https://github.com/honua-io/honua-sdk-dotnet/commit/c9d31fd73440bebfb0c6f838efc94e5310153b51))
* **geoservices:** type the remaining ArcGIS importer layer and service members ([#379](https://github.com/honua-io/honua-sdk-dotnet/issues/379)) ([3165cd5](https://github.com/honua-io/honua-sdk-dotnet/commit/3165cd5a1c8532a50f8107019a7b060f03f47f72))
* graduate admin identity and license contracts ([c4dedb9](https://github.com/honua-io/honua-sdk-dotnet/commit/c4dedb97341f1067fd93de8b22d0274cc766c6b2))
* graduate admin identity and license contracts ([c6b4027](https://github.com/honua-io/honua-sdk-dotnet/commit/c6b4027b2722423094778decf697543eda3377f5))
* **grpc,abstractions:** migrate mobile-side transport mappings ([#154](https://github.com/honua-io/honua-sdk-dotnet/issues/154)) ([c94333f](https://github.com/honua-io/honua-sdk-dotnet/commit/c94333f9cd523110eb2f42953d7950613f9a2f69))
* **grpc,geoservices,ogcfeatures,offline:** expose RequestConverters publicly and surface Geometry transitively ([#155](https://github.com/honua-io/honua-sdk-dotnet/issues/155)) ([919077a](https://github.com/honua-io/honua-sdk-dotnet/commit/919077a86caef9bc5a7ee05e2c6b96589f6d835a))
* migrate mobile content from honua-server ([c45fc05](https://github.com/honua-io/honua-sdk-dotnet/commit/c45fc05e09a7ad2aaed8ff6fd5c5641e07f244c2))
* **offline:** add reusable sync core ([1b6fb56](https://github.com/honua-io/honua-sdk-dotnet/commit/1b6fb56f5292662d2c5a81269995d8a9616d0f95))
* **offline:** add reusable sync core ([b8cb509](https://github.com/honua-io/honua-sdk-dotnet/commit/b8cb5092cd0f987ae87f4927bb151dc11fafd29b))
* **offline:** migrate replica sync HTTP client from honua-mobile ([#153](https://github.com/honua-io/honua-sdk-dotnet/issues/153)) ([5c82ab8](https://github.com/honua-io/honua-sdk-dotnet/commit/5c82ab8d4b4258cae07cd591e62d208a9e2845f8))
* **offline:** scope extractChanges by server generation ([#199](https://github.com/honua-io/honua-sdk-dotnet/issues/199)) ([b73a460](https://github.com/honua-io/honua-sdk-dotnet/commit/b73a460b21bcf98e4515073e4c203ff3e923284a))
* **ogc:** add an OGC API Tiles client ([#484](https://github.com/honua-io/honua-sdk-dotnet/issues/484)) ([59b8be4](https://github.com/honua-io/honua-sdk-dotnet/commit/59b8be4ddb703e1e94cd6aa8d6f78b0444fc4a9d))
* **processes:** add bounded execution helpers and buffer clip example ([#452](https://github.com/honua-io/honua-sdk-dotnet/issues/452)) ([43a2ca7](https://github.com/honua-io/honua-sdk-dotnet/commit/43a2ca765828a8ccc6c1d766456ed41c54700348))
* **raster:** reach raster client via AddHonua DI and implement IHonuaRasterDataClient ([#220](https://github.com/honua-io/honua-sdk-dotnet/issues/220)) ([2333f3b](https://github.com/honua-io/honua-sdk-dotnet/commit/2333f3bee92bb7e09249096ebf83b742a40dee00))
* **release:** declare the honua-server capability baseline ([#427](https://github.com/honua-io/honua-sdk-dotnet/issues/427)) ([8d530e1](https://github.com/honua-io/honua-sdk-dotnet/commit/8d530e1c3938adbd5fea6b8dc031a0d7bafdf6f5))
* rename GeoServices REST SDK API identifiers ([#488](https://github.com/honua-io/honua-sdk-dotnet/issues/488)) ([be03533](https://github.com/honua-io/honua-sdk-dotnet/commit/be035331267355a06c401bcc91466856794c4802))
* SDK publishing, geocoding client, and developer docs ([#7](https://github.com/honua-io/honua-sdk-dotnet/issues/7)) ([b4f6487](https://github.com/honua-io/honua-sdk-dotnet/commit/b4f64875af7472a6d5bbebcd90432043a1356f74))
* sdk(dotnet): add FeatureServer and OGC API Features read/query clients ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([390a50d](https://github.com/honua-io/honua-sdk-dotnet/commit/390a50d5295926c284713f7605c0d6dd657c5113))
* sdk(dotnet): add WFS read/query client ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([95a5cd2](https://github.com/honua-io/honua-sdk-dotnet/commit/95a5cd2ddeabb79d7d665fd8eada614b8832ff26))
* **studio:** adopt the Honua vocabulary and a retired-term guard ([#521](https://github.com/honua-io/honua-sdk-dotnet/issues/521)) ([7511d7b](https://github.com/honua-io/honua-sdk-dotnet/commit/7511d7b6fa54d1aa0a9b4faae8454345b5fa6bc8))
* **studio:** capability-manifest + Studio package-family clients (C1 remainder) ([#253](https://github.com/honua-io/honua-sdk-dotnet/issues/253)) ([52b1d4d](https://github.com/honua-io/honua-sdk-dotnet/commit/52b1d4dae5ab878d54dc7d28e060b0f91d8870b0))
* **studio:** contentHashInput on version reads and publicationUrl on publish requests ([#425](https://github.com/honua-io/honua-sdk-dotnet/issues/425)) ([ce5635d](https://github.com/honua-io/honua-sdk-dotnet/commit/ce5635d6fa7d7a4b231a9c2dadc73e89ea711889))
* **studio:** support governed publication and exact content pointers ([#390](https://github.com/honua-io/honua-sdk-dotnet/issues/390)) ([ded4f41](https://github.com/honua-io/honua-sdk-dotnet/commit/ded4f41e4eba590cb3e57b2e0808449d09872c3e))
* support .NET 10 and .NET 11 library targets ([#529](https://github.com/honua-io/honua-sdk-dotnet/issues/529)) ([9c2e000](https://github.com/honua-io/honua-sdk-dotnet/commit/9c2e000177c4bcb5fbb4f46a863a9f3ae7a245c7))


### Bug Fixes

* **abstractions:** disable HTTP auto-redirect by default to stop X-API-Key leak ([#215](https://github.com/honua-io/honua-sdk-dotnet/issues/215)) ([130e4ef](https://github.com/honua-io/honua-sdk-dotnet/commit/130e4efef7f82dfc4dce66ced8cb9f3ffd2305a8))
* **abstractions:** resolve FeatureStreamEventBuffer completion/backpressure deadlocks ([#208](https://github.com/honua-io/honua-sdk-dotnet/issues/208)) ([34218ae](https://github.com/honua-io/honua-sdk-dotnet/commit/34218ae82c542ff89c1570425fd91becf5b64cbc)), closes [#201](https://github.com/honua-io/honua-sdk-dotnet/issues/201)
* address certification evidence by digest ([328b0a6](https://github.com/honua-io/honua-sdk-dotnet/commit/328b0a670453a59d5d42fe80e26f8e75ecde712c))
* address geometry review feedback ([3c4e250](https://github.com/honua-io/honua-sdk-dotnet/commit/3c4e250ad515b128b20190154f61747da250cb47))
* address repo review findings ([d8771ec](https://github.com/honua-io/honua-sdk-dotnet/commit/d8771ec15a1ac7fef78305f3e35e0208250cd480))
* address repo review findings ([c5288bf](https://github.com/honua-io/honua-sdk-dotnet/commit/c5288bffc718d20a4eb4016d74562829da6a5525))
* **admin:** enforce the declared first-release server floor ([#457](https://github.com/honua-io/honua-sdk-dotnet/issues/457)) ([d37bc5e](https://github.com/honua-io/honua-sdk-dotnet/commit/d37bc5eede247d48b18158fe74072d3c0389382e))
* align .NET SDK publishing baseline ([9d14096](https://github.com/honua-io/honua-sdk-dotnet/commit/9d1409611aff6fa47bc56bc6222709d995504733))
* align certification pin and mutation facets ([b06da18](https://github.com/honua-io/honua-sdk-dotnet/commit/b06da18db76b213e9ba8f537d2b9ec05dd8ddc14))
* align conformance fixture contract ([4946d6c](https://github.com/honua-io/honua-sdk-dotnet/commit/4946d6c1607a5970a711a766e44e1383f60dd005))
* align SDK with current gRPC contract ([c93fdf3](https://github.com/honua-io/honua-sdk-dotnet/commit/c93fdf32549f978e4ad99dbefcc64bfe150de051))
* assign certification gap owners precisely ([5b10e76](https://github.com/honua-io/honua-sdk-dotnet/commit/5b10e7661c6e5db582d2810c8a753799aae48a26))
* bind certification to candidate cuts and published package identity ([#450](https://github.com/honua-io/honua-sdk-dotnet/issues/450)) ([fa2a66f](https://github.com/honua-io/honua-sdk-dotnet/commit/fa2a66ff0d5162fc44f3edcf52ec0356fa048252))
* bind certification to concrete clients ([110ad58](https://github.com/honua-io/honua-sdk-dotnet/commit/110ad581a5c838c36726c9775f6523a065db8182))
* **build:** keep NuGet audit advisories as warnings, never restore errors ([#522](https://github.com/honua-io/honua-sdk-dotnet/issues/522)) ([54afed8](https://github.com/honua-io/honua-sdk-dotnet/commit/54afed880aca5cd4a54e876e61020cf811652b35))
* **build:** pin patched .NET native toolchain ([#510](https://github.com/honua-io/honua-sdk-dotnet/issues/510)) ([01371ae](https://github.com/honua-io/honua-sdk-dotnet/commit/01371ae9983c2a665e6db596aff15bc981d22431))
* **capabilities:** preserve lifecycle governance fields ([#330](https://github.com/honua-io/honua-sdk-dotnet/issues/330)) ([28c4a03](https://github.com/honua-io/honua-sdk-dotnet/commit/28c4a03156636ff800f2d1c79e76c15cd4df69b8))
* **catalogs:** keep following next-links across empty intermediate pages ([#242](https://github.com/honua-io/honua-sdk-dotnet/issues/242)) ([d522688](https://github.com/honua-io/honua-sdk-dotnet/commit/d5226883ac38a5abaec2067dcf15e95c8cdf6dc1))
* **certification:** accept the nightly dispatch id and bind producer_run into executed receipts ([#475](https://github.com/honua-io/honua-sdk-dotnet/issues/475)) ([817ca26](https://github.com/honua-io/honua-sdk-dotnet/commit/817ca2620d6d7e276fa2c878d4b724b125e01376))
* **certification:** align evidence with release ledger ([573c541](https://github.com/honua-io/honua-sdk-dotnet/commit/573c5416ffa982ebf97b331d34b1d9c8721931a1))
* **certification:** align the certify pin with the release manifest ([#449](https://github.com/honua-io/honua-sdk-dotnet/issues/449)) ([c49039f](https://github.com/honua-io/honua-sdk-dotnet/commit/c49039f1e2cb0722324281e8cfd06d7dc6b8f639)), closes [#308](https://github.com/honua-io/honua-sdk-dotnet/issues/308)
* **certification:** apply the sdk-protocol overlay before release operations ([#483](https://github.com/honua-io/honua-sdk-dotnet/issues/483)) ([1da6ed4](https://github.com/honua-io/honua-sdk-dotnet/commit/1da6ed49b2e17ed48f6759353999e3c669560c78))
* **certification:** bind .NET receipt v2 to immutable governed context ([#435](https://github.com/honua-io/honua-sdk-dotnet/issues/435)) ([76a8064](https://github.com/honua-io/honua-sdk-dotnet/commit/76a80648176465a193b6442ca1ddf5ec839fa9f0))
* **certification:** bind the attested 2026.1 candidate and govern fixture gaps ([#318](https://github.com/honua-io/honua-sdk-dotnet/issues/318)) ([3e47aa1](https://github.com/honua-io/honua-sdk-dotnet/commit/3e47aa15723ab1a3b2c5e83da13f8360c295a88d))
* **certification:** boot release certification with licensing disabled ([e7319e7](https://github.com/honua-io/honua-sdk-dotnet/commit/e7319e7ddc38aa7d5ad12549338fe4746a508f76))
* **certification:** boot release certification with licensing disabled ([b7ba420](https://github.com/honua-io/honua-sdk-dotnet/commit/b7ba420d711e99ffb27848c413b09fbb92cf554c))
* **certification:** catalog concrete SDK extensions ([0b81b91](https://github.com/honua-io/honua-sdk-dotnet/commit/0b81b9190d208cdacbc5b12005e5eabe77731eec))
* **certification:** catalog concrete typed clients ([26c1d5e](https://github.com/honua-io/honua-sdk-dotnet/commit/26c1d5eb3547c0c3f34596a3015a8b4e7f21b7e4))
* **certification:** certify the installed package's operations and keep unrun fixture rows as skips ([#471](https://github.com/honua-io/honua-sdk-dotnet/issues/471)) ([c49fb4c](https://github.com/honua-io/honua-sdk-dotnet/commit/c49fb4cda2fbb035c8c2cf0b0cd8b720ac5f4c99)), closes [#456](https://github.com/honua-io/honua-sdk-dotnet/issues/456)
* **certification:** classify replica unregister mutation ([92be47e](https://github.com/honua-io/honua-sdk-dotnet/commit/92be47e362a5cddb6eebfbcfbc10e3bf2b2af524))
* **certification:** enumerate replica client semantics ([5673a41](https://github.com/honua-io/honua-sdk-dotnet/commit/5673a41ed169e4cc6d86819d1257bccbbb3ca2b9))
* **certification:** exercise FeatureServer edits with disabled licensing ([#321](https://github.com/honua-io/honua-sdk-dotnet/issues/321)) ([af8f131](https://github.com/honua-io/honua-sdk-dotnet/commit/af8f1311f6df3fcb5201779f9d40b26fc4ced416))
* **certification:** follow the published Honua.Sdk pin ([#420](https://github.com/honua-io/honua-sdk-dotnet/issues/420)) ([1ebbf26](https://github.com/honua-io/honua-sdk-dotnet/commit/1ebbf26190cf2b15441bdfd83e4fb3f074ac26b5))
* **certification:** include default SDK operations ([126a4e3](https://github.com/honua-io/honua-sdk-dotnet/commit/126a4e372da02d0e9793a93657be263cb11679b4))
* **certification:** pin the certified SDK package and server candidate in one file ([#412](https://github.com/honua-io/honua-sdk-dotnet/issues/412)) ([dfcb83f](https://github.com/honua-io/honua-sdk-dotnet/commit/dfcb83f64df66ffd35858656a08af106f349d656))
* **certification:** preserve exact SDK operations ([4b00c52](https://github.com/honua-io/honua-sdk-dotnet/commit/4b00c5209106abb3c7b9b2997da97f5b207565d9))
* **certification:** read OCI image creation timestamp ([bc5ffea](https://github.com/honua-io/honua-sdk-dotnet/commit/bc5ffea6ece02e5d7b414fbb343639058f75dbb2))
* **certification:** read row licensing from the pinned catalog and pin honua-release trunk ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([fb2bb4f](https://github.com/honua-io/honua-sdk-dotnet/commit/fb2bb4fde31328b650f6a2865b65a8dfe88ac14b))
* **certification:** refresh API-key operation ledger ([#530](https://github.com/honua-io/honua-sdk-dotnet/issues/530)) ([d6e467a](https://github.com/honua-io/honua-sdk-dotnet/commit/d6e467afa073b316b1f051b55da228ddfa8a84d2))
* **certification:** refuse a pass for governed rows with no executing test ([#482](https://github.com/honua-io/honua-sdk-dotnet/issues/482)) ([44d5ebd](https://github.com/honua-io/honua-sdk-dotnet/commit/44d5ebd903caf95144b340235608ff9c0f13ed3f))
* **certification:** require retained signed entitlement proof for licensed passes ([#460](https://github.com/honua-io/honua-sdk-dotnet/issues/460)) ([686d90b](https://github.com/honua-io/honua-sdk-dotnet/commit/686d90b01f0c351d498f1a6273bf82ed66d0cec8))
* **certification:** run the trunk harness against the dispatched pinned package ([#478](https://github.com/honua-io/honua-sdk-dotnet/issues/478)) ([6226958](https://github.com/honua-io/honua-sdk-dotnet/commit/622695892bdcd9b1663025d2bf0af60aee7dc4cb))
* **certification:** verify SDK evidence provenance ([f966929](https://github.com/honua-io/honua-sdk-dotnet/commit/f966929509f1df4f8127118afe8537433bd50933))
* certify SDK version changes ([b80255b](https://github.com/honua-io/honua-sdk-dotnet/commit/b80255b0660eacfd6c4945d3755f8dda7faa79c4))
* **ci:** ask the ephemeral server for WFS at the route it actually serves ([#355](https://github.com/honua-io/honua-sdk-dotnet/issues/355)) ([d2e2283](https://github.com/honua-io/honua-sdk-dotnet/commit/d2e2283593a8081ffbc72e8ecda6875a97e356f2))
* **ci:** authenticate release PRs with the bot App ([#526](https://github.com/honua-io/honua-sdk-dotnet/issues/526)) ([c2cf645](https://github.com/honua-io/honua-sdk-dotnet/commit/c2cf6458ff71839616f945a4f44d9ffc9b27c20d))
* **ci:** bump reusable-scorecard pin past the dead v2.4.0 image ([#325](https://github.com/honua-io/honua-sdk-dotnet/issues/325)) ([db34923](https://github.com/honua-io/honua-sdk-dotnet/commit/db34923c8185f99afe9e34f3573ada301d85648b))
* **ci:** dispatch the publish after release-please cuts a tag ([#367](https://github.com/honua-io/honua-sdk-dotnet/issues/367)) ([4b87045](https://github.com/honua-io/honua-sdk-dotnet/commit/4b87045220b3946dd492717db0cb634d3cbcbd0b))
* **ci:** let the ephemeral server speak h2c on the port the suite uses ([#356](https://github.com/honua-io/honua-sdk-dotnet/issues/356)) ([3282b27](https://github.com/honua-io/honua-sdk-dotnet/commit/3282b278b65af00004c60cc2fc28f8e6aaa426d8))
* **ci:** pin and verify the SDK workload manifest tuple ([#444](https://github.com/honua-io/honua-sdk-dotnet/issues/444)) ([76adb74](https://github.com/honua-io/honua-sdk-dotnet/commit/76adb747eb783401bcd708c5579a0927a130196e))
* **ci:** pin NuGet/login to a SHA that exists ([#360](https://github.com/honua-io/honua-sdk-dotnet/issues/360)) ([45c4bef](https://github.com/honua-io/honua-sdk-dotnet/commit/45c4bef8c54e45c93d8f5d3d493cfa25ca4f5fca))
* **ci:** point the staging gRPC client at the h2c endpoint ([#357](https://github.com/honua-io/honua-sdk-dotnet/issues/357)) ([d9ac54d](https://github.com/honua-io/honua-sdk-dotnet/commit/d9ac54dfc64e652f70d7e3999b62164c9b166c30))
* **ci:** prefer the installed SDK version for release validation ([#388](https://github.com/honua-io/honua-sdk-dotnet/issues/388)) ([bba38f5](https://github.com/honua-io/honua-sdk-dotnet/commit/bba38f5e8cab0417120d283a901f2020e3920362))
* **ci:** refresh exact .NET SDK pin ([0e7d096](https://github.com/honua-io/honua-sdk-dotnet/commit/0e7d096c59c0b5d6de568f0d274c673b845c37d8))
* **ci:** skip NuGetAudit on the API-compat baseline restore only ([#350](https://github.com/honua-io/honua-sdk-dotnet/issues/350)) ([8091b9f](https://github.com/honua-io/honua-sdk-dotnet/commit/8091b9ff92a62c6ef0c310f2523a3998f8e70176))
* **ci:** skip release lock refresh after promotion ([#543](https://github.com/honua-io/honua-sdk-dotnet/issues/543)) ([bee0eba](https://github.com/honua-io/honua-sdk-dotnet/commit/bee0ebae6425068f8f2e2942b518dfade769c6f4))
* **ci:** stop the publish smoke test referencing itself ([#364](https://github.com/honua-io/honua-sdk-dotnet/issues/364)) ([1f2f8a6](https://github.com/honua-io/honua-sdk-dotnet/commit/1f2f8a6bda0dfd01b6be6aed2985a82a1b5c6e21))
* **ci:** unblock .NET publication — ephemeral staging server, and a legible preflight ([#347](https://github.com/honua-io/honua-sdk-dotnet/issues/347)) ([c3d4378](https://github.com/honua-io/honua-sdk-dotnet/commit/c3d4378c7e872acbe81d76a5ad41a6d65f00f333))
* **ci:** verify managed release PRs through eligible readiness events ([#442](https://github.com/honua-io/honua-sdk-dotnet/issues/442)) ([2c7ea5f](https://github.com/honua-io/honua-sdk-dotnet/commit/2c7ea5f9dd46749b2aaaf726067411fa8493deec))
* classify explicit pagination operations ([613945f](https://github.com/honua-io/honua-sdk-dotnet/commit/613945f2e4e0aa7e8160e5244506e34aa54161ee))
* close SDK certification evidence gaps ([3ed4401](https://github.com/honua-io/honua-sdk-dotnet/commit/3ed4401efa14a8a966a5b553b3df7f5cd235e01b))
* **conformance:** migrate honua-server before applying the canary seed ([#451](https://github.com/honua-io/honua-sdk-dotnet/issues/451)) ([fd350a4](https://github.com/honua-io/honua-sdk-dotnet/commit/fd350a4998c1b657fcfba3e61265ab0f7678b7c1))
* **conformance:** unbind the moving canary from trunk HEAD's build verdict ([#302](https://github.com/honua-io/honua-sdk-dotnet/issues/302)) ([a5fb6f5](https://github.com/honua-io/honua-sdk-dotnet/commit/a5fb6f54a34524ea19e9e635e4c6aa258aec11c5)), closes [#300](https://github.com/honua-io/honua-sdk-dotnet/issues/300)
* **conformance:** unblock the compatibility canary and separate harness failures from drift ([#299](https://github.com/honua-io/honua-sdk-dotnet/issues/299)) ([dfb3cb2](https://github.com/honua-io/honua-sdk-dotnet/commit/dfb3cb2f65331354705aa5a4bc66710208f50a13))
* correct GML numeric typing and Esri polygon ring orientation ([#239](https://github.com/honua-io/honua-sdk-dotnet/issues/239)) ([96bd16d](https://github.com/honua-io/honua-sdk-dotnet/commit/96bd16d6913951bf81b818ed0989a32785ddcdb5))
* correct release please tag separator ([fb81b1e](https://github.com/honua-io/honua-sdk-dotnet/commit/fb81b1e8d78936c0a773bf3cd831e859f5dc7458))
* correct release please tag separator ([06f18ba](https://github.com/honua-io/honua-sdk-dotnet/commit/06f18bac8992cd80130bd296b3bf9e652b0d8930))
* correct vendored proto license header to Apache-2.0 ([#240](https://github.com/honua-io/honua-sdk-dotnet/issues/240)) ([2308379](https://github.com/honua-io/honua-sdk-dotnet/commit/23083799d4ccb7dc4b56703e19855f18702376ee))
* **deps:** bump Microsoft.SourceLink.GitHub past the CVE-2026-62900 Microsoft.Build.Tasks.Git advisory ([#344](https://github.com/honua-io/honua-sdk-dotnet/issues/344)) ([4aedb85](https://github.com/honua-io/honua-sdk-dotnet/commit/4aedb8551463e5718112e8697fa9016bb64b2cb0))
* **docs:** report published .NET SDK availability ([#536](https://github.com/honua-io/honua-sdk-dotnet/issues/536)) ([6630054](https://github.com/honua-io/honua-sdk-dotnet/commit/6630054f356b14afbfabb5ec59672610d02ee03c))
* embed canonical TRX evidence receipts ([70a3916](https://github.com/honua-io/honua-sdk-dotnet/commit/70a39167d29645d07eea291dc0ee74998c436437))
* emit bound certification receipts ([9c37eb4](https://github.com/honua-io/honua-sdk-dotnet/commit/9c37eb43f8f72271773925a7e5c8aa035392b4d8))
* emit digest-bound SDK evidence ([40de842](https://github.com/honua-io/honua-sdk-dotnet/commit/40de842292eaef19afacf6a7f83a150fb9de6e0c))
* emit federated certification fragments ([2e6f4fe](https://github.com/honua-io/honua-sdk-dotnet/commit/2e6f4feed87268943eaa7ea75a016fa9c03bb354))
* **errors:** unify SDK error contract and stop bogus HttpStatusCode from GeoServices codes ([#235](https://github.com/honua-io/honua-sdk-dotnet/issues/235)) ([2896412](https://github.com/honua-io/honua-sdk-dotnet/commit/289641262232b25d9dbb711cf39cb6e18d9be3f6))
* **example:** drain pending sync ops into a snapshot to honor retry backoff ([#244](https://github.com/honua-io/honua-sdk-dotnet/issues/244)) ([1bd0e2a](https://github.com/honua-io/honua-sdk-dotnet/commit/1bd0e2a93932ba056cb0a16e31218e24c845598b))
* **geoservices,ogc:** stream feature query/export responses and keep idempotent /query retryable ([#234](https://github.com/honua-io/honua-sdk-dotnet/issues/234)) ([f97c5cb](https://github.com/honua-io/honua-sdk-dotnet/commit/f97c5cb2a648087da2ec47f7c32cbe74c3bce3eb))
* **geoservices:** preserve nullable/editable tri-state and WKT on FeatureServerField/FeatureServerSpatialReference ([#383](https://github.com/honua-io/honua-sdk-dotnet/issues/383)) ([868502d](https://github.com/honua-io/honua-sdk-dotnet/commit/868502d9dcf00352abf969847cf9747916ae26ef))
* **geoservices:** project GeoJSON Point geometry to FeatureServer {x,y} ([#156](https://github.com/honua-io/honua-sdk-dotnet/issues/156)) ([b9e2d1e](https://github.com/honua-io/honua-sdk-dotnet/commit/b9e2d1e6ae62880bb74731019e353c31404e3d7c))
* **geoservices:** refuse ArcGIS source credentials over plain HTTP and bind them to the source origin ([#470](https://github.com/honua-io/honua-sdk-dotnet/issues/470)) ([2121ab4](https://github.com/honua-io/honua-sdk-dotnet/commit/2121ab488c749af9541d3ddcfdf7df5bc23f3112))
* **geoservices:** route and certify geometry operations ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([#541](https://github.com/honua-io/honua-sdk-dotnet/issues/541)) ([8c9abc1](https://github.com/honua-io/honua-sdk-dotnet/commit/8c9abc18e80b71065f7ec66472b3df46b5a04406))
* harden auto-pagination handling and GeoServices error-code mapping ([#238](https://github.com/honua-io/honua-sdk-dotnet/issues/238)) ([6c34152](https://github.com/honua-io/honua-sdk-dotnet/commit/6c3415230eb58a6819963824c783ade7fae63135))
* harden grpc transport and proto conversion ([1dae822](https://github.com/honua-io/honua-sdk-dotnet/commit/1dae822fbeb8b81a80e4fa6690ff0001213aa978))
* harden SDK compatibility and release gates ([#268](https://github.com/honua-io/honua-sdk-dotnet/issues/268)) ([fc23997](https://github.com/honua-io/honua-sdk-dotnet/commit/fc23997745a09f1c11fd3e77de52cf0c041b5441))
* honor gRPC paging and typed JSON ([5876dee](https://github.com/honua-io/honua-sdk-dotnet/commit/5876dee16f7576d56e97b700f4f6895d02a462fe))
* honor zero object id query limit ([c2f08b7](https://github.com/honua-io/honua-sdk-dotnet/commit/c2f08b7f7b39ef733f548f0e140b65634429cf28))
* **http:** normalize transport and problem responses ([#332](https://github.com/honua-io/honua-sdk-dotnet/issues/332)) ([a07d918](https://github.com/honua-io/honua-sdk-dotnet/commit/a07d918ee121668029fea6b4e8106fe8cb3daae1))
* integrate workflow and SDK audit fixes ([#255](https://github.com/honua-io/honua-sdk-dotnet/issues/255)) ([6da2ae6](https://github.com/honua-io/honua-sdk-dotnet/commit/6da2ae6b70649acbf910b0a85c1c7f27c18e2ceb))
* map explicit source facade certification ([d490284](https://github.com/honua-io/honua-sdk-dotnet/commit/d490284474d859b559b87a8f5aaa146da31b30c4))
* **offline:** preserve replica download edits and applied generations ([#416](https://github.com/honua-io/honua-sdk-dotnet/issues/416)) ([c4c106e](https://github.com/honua-io/honua-sdk-dotnet/commit/c4c106e9a87869d2cc080a26a1063d5898108080))
* **ogcfeatures:** map vector extension fallback failures to HonuaException ([#243](https://github.com/honua-io/honua-sdk-dotnet/issues/243)) ([a6fffce](https://github.com/honua-io/honua-sdk-dotnet/commit/a6fffced1eee30e0848e499bb2c9fe5568768f99))
* pre-release audit S2 correctness fixes (auth, parser, gRPC datetime, docs) ([#229](https://github.com/honua-io/honua-sdk-dotnet/issues/229)) ([34c8d99](https://github.com/honua-io/honua-sdk-dotnet/commit/34c8d99cff05d1ff687d627eed7a53b3e008f716))
* preserve certification gap ownership ([f351a03](https://github.com/honua-io/honua-sdk-dotnet/commit/f351a031b0a2cc7fce5d41021a84e00b52ca1a27))
* preserve governed lineage in feature events ([#334](https://github.com/honua-io/honua-sdk-dotnet/issues/334)) ([#336](https://github.com/honua-io/honua-sdk-dotnet/issues/336)) ([bcbddb7](https://github.com/honua-io/honua-sdk-dotnet/commit/bcbddb798b618872f3aeb8d4e432121f2ab074fb))
* preserve mutation certification facets ([70c0b38](https://github.com/honua-io/honua-sdk-dotnet/commit/70c0b380539684121919ea2549ee6ae9741d6a81))
* promote compatible conformance pins ([3573416](https://github.com/honua-io/honua-sdk-dotnet/commit/35734167fa120d12af2aa3ae872c2a7a4dc698f2))
* **reliability:** scale resilience timeouts to budget; mark offline pull as full-refresh ([#231](https://github.com/honua-io/honua-sdk-dotnet/issues/231)) ([5961dba](https://github.com/honua-io/honua-sdk-dotnet/commit/5961dba45a5dc7f69251f312a24bd1ba0d0492b7))
* remove Phase 0 docs from wrong repository ([baaf2e6](https://github.com/honua-io/honua-sdk-dotnet/commit/baaf2e658a23e98a683a20c737bfce224d885c37))
* **resilience:** correct default resilience config that broke clients on first use ([#212](https://github.com/honua-io/honua-sdk-dotnet/issues/212)) ([c97a9a9](https://github.com/honua-io/honua-sdk-dotnet/commit/c97a9a996c7efeacce8ce5201f106324918a8387)), closes [#200](https://github.com/honua-io/honua-sdk-dotnet/issues/200)
* restore catalog service discovery ([#313](https://github.com/honua-io/honua-sdk-dotnet/issues/313)) ([3d72952](https://github.com/honua-io/honua-sdk-dotnet/commit/3d729520f1e9139f3d368235d0f87630fec027db))
* restrict pagination certification facets ([7514483](https://github.com/honua-io/honua-sdk-dotnet/commit/75144832b7c4dc648c257a351a6031b61f688b8c))
* retain SDK source identity ([25438bc](https://github.com/honua-io/honua-sdk-dotnet/commit/25438bc8b138c61fd2442e524afbbf9fddadc852))
* **sdk:** align discovery and publication clients ([#408](https://github.com/honua-io/honua-sdk-dotnet/issues/408), [#410](https://github.com/honua-io/honua-sdk-dotnet/issues/410), [#411](https://github.com/honua-io/honua-sdk-dotnet/issues/411)) ([#424](https://github.com/honua-io/honua-sdk-dotnet/issues/424)) ([02d233e](https://github.com/honua-io/honua-sdk-dotnet/commit/02d233e56c502b86c23f688bcb27e115265d6c3c))
* **sdk:** bound REST attempt timeouts through the response body ([#417](https://github.com/honua-io/honua-sdk-dotnet/issues/417)) ([dde57dc](https://github.com/honua-io/honua-sdk-dotnet/commit/dde57dc3d5cfe27d62f1d9c61fd25b17994ddad6))
* **sdk:** close pagination open-redirect bypass and tighten error-model fidelity ([#246](https://github.com/honua-io/honua-sdk-dotnet/issues/246)) ([e243114](https://github.com/honua-io/honua-sdk-dotnet/commit/e2431146a1a628da553a40fc6516b9ce3a474a76))
* **sdk:** harden query errors and release lock refresh ([3495df6](https://github.com/honua-io/honua-sdk-dotnet/commit/3495df6a933c0fbba6aa1d7ee18a29339c7d5d29))
* **sdk:** reject dot-segment route ids and keep each Console Share registration ([#480](https://github.com/honua-io/honua-sdk-dotnet/issues/480)) ([bda112f](https://github.com/honua-io/honua-sdk-dotnet/commit/bda112f68c8f2bbee8e803d8ad3e84e92ec59197))
* **security:** exclude generated CodeQL sources and lock release smoke restore ([#337](https://github.com/honua-io/honua-sdk-dotnet/issues/337)) ([49007ec](https://github.com/honua-io/honua-sdk-dotnet/commit/49007ec27649efb31d34fb1edf3f77f9e2d1165c))
* separate certification scope from outcomes ([6c1e2e4](https://github.com/honua-io/honua-sdk-dotnet/commit/6c1e2e405b1fdc1a9eaf4f42533d1c230abb13ad))
* **staging:** load ephemeral server from immutable candidate pins ([#458](https://github.com/honua-io/honua-sdk-dotnet/issues/458)) ([7582582](https://github.com/honua-io/honua-sdk-dotnet/commit/7582582155cbdcb8d053cac04bcbb1caf78de3fc))
* use Path.Join for the conformance fixture path ([#368](https://github.com/honua-io/honua-sdk-dotnet/issues/368)) ([5dc8374](https://github.com/honua-io/honua-sdk-dotnet/commit/5dc8374cd980973528cb0204b451747b47bb9afa))
* validate candidate-cut hours before calendar parsing ([#502](https://github.com/honua-io/honua-sdk-dotnet/issues/502)) ([626ecb3](https://github.com/honua-io/honua-sdk-dotnet/commit/626ecb34ee2c372272f21e651911256fc3eaf59f))


### Documentation

* add OpenSSF Scorecard badge ([#193](https://github.com/honua-io/honua-sdk-dotnet/issues/193)) ([f46085f](https://github.com/honua-io/honua-sdk-dotnet/commit/f46085f52dca90261b122235a0caf84637644679))
* add source-backed feature map ([555fda9](https://github.com/honua-io/honua-sdk-dotnet/commit/555fda9bbd5add0f6dc135b454516bf2105db107))
* **admin:** correct the service-protocol list from 5 values to 19 ([#345](https://github.com/honua-io/honua-sdk-dotnet/issues/345)) ([49160ba](https://github.com/honua-io/honua-sdk-dotnet/commit/49160baa07fd94dd7f47c33844256834374cc75d))
* **agents:** cut AGENTS.md to a 75-line digest with fleet block v2 ([#463](https://github.com/honua-io/honua-sdk-dotnet/issues/463)) ([fce4f79](https://github.com/honua-io/honua-sdk-dotnet/commit/fce4f79b90d2f41dbe5870ea2305cd62b0db0172))
* **agents:** replace shared dev-environment rules with generated fleet block ([#461](https://github.com/honua-io/honua-sdk-dotnet/issues/461)) ([8e718df](https://github.com/honua-io/honua-sdk-dotnet/commit/8e718df139b45d6abaf46ca566eba5088c683c77))
* align authentication retry guidance with transport policies ([#539](https://github.com/honua-io/honua-sdk-dotnet/issues/539)) ([ac4cd6f](https://github.com/honua-io/honua-sdk-dotnet/commit/ac4cd6fc085c57f74cc4bc5f7bc5b9b70792c59d))
* clarify outside contribution policy ([#552](https://github.com/honua-io/honua-sdk-dotnet/issues/552)) ([#553](https://github.com/honua-io/honua-sdk-dotnet/issues/553)) ([ddd9ddf](https://github.com/honua-io/honua-sdk-dotnet/commit/ddd9ddf2cdbdac71839575abdfcbf4fe0ab409a2))
* correct stable package feed availability ([#392](https://github.com/honua-io/honua-sdk-dotnet/issues/392)) ([35c979a](https://github.com/honua-io/honua-sdk-dotnet/commit/35c979aef504a052466a26f68c10cc9ea348b017))
* correct standalone geofencing examples ([#542](https://github.com/honua-io/honua-sdk-dotnet/issues/542)) ([45487b2](https://github.com/honua-io/honua-sdk-dotnet/commit/45487b2218a598d73ba14c0113ba1b90c8a05e45))
* **examples:** remove stale mobile delivery claims ([#453](https://github.com/honua-io/honua-sdk-dotnet/issues/453)) ([1647862](https://github.com/honua-io/honua-sdk-dotnet/commit/16478622a4855a79f3c8de61bf2828f94fc25978))
* fix incorrect server namespace in install docs ([0350a30](https://github.com/honua-io/honua-sdk-dotnet/commit/0350a305c0ccb07fbe5d1e174bf6381ae11e2222))
* lead customer migrations with gRPC and cloud-native files ([#528](https://github.com/honua-io/honua-sdk-dotnet/issues/528)) ([364ba97](https://github.com/honua-io/honua-sdk-dotnet/commit/364ba97ea35d3253a6342aca99b49521add7df44))
* lead install docs with the working GitHub Packages channel ([#286](https://github.com/honua-io/honua-sdk-dotnet/issues/286)) ([ecc2ae8](https://github.com/honua-io/honua-sdk-dotnet/commit/ecc2ae842c84d006dc706ae1053b200783d071ea))
* make the .NET quickstart's commands match what they do ([#384](https://github.com/honua-io/honua-sdk-dotnet/issues/384)) ([cb46778](https://github.com/honua-io/honua-sdk-dotnet/commit/cb46778f83ff9344e391cebd0f01203f0bd6f908))
* make the getting-started blocks run against the 2026.1 candidate ([#409](https://github.com/honua-io/honua-sdk-dotnet/issues/409)) ([38edc98](https://github.com/honua-io/honua-sdk-dotnet/commit/38edc9827431d991c633ce7b9ea74ecae309a14f)), closes [#407](https://github.com/honua-io/honua-sdk-dotnet/issues/407)
* nuget.org is the current channel, not a plan ([#369](https://github.com/honua-io/honua-sdk-dotnet/issues/369)) ([ef90ce2](https://github.com/honua-io/honua-sdk-dotnet/commit/ef90ce273fb218244eef32ab60c0937f30c8f865))
* **okf:** bring honua-sdk-dotnet into the OKF bundle ([#349](https://github.com/honua-io/honua-sdk-dotnet/issues/349)) ([ea05803](https://github.com/honua-io/honua-sdk-dotnet/commit/ea058036e915537e47ffd627a15c187d660f7bcd))
* **okf:** derive the GitBook table of contents from the bundle ([#352](https://github.com/honua-io/honua-sdk-dotnet/issues/352)) ([24a3c38](https://github.com/honua-io/honua-sdk-dotnet/commit/24a3c38c1229e2b0a5a846723961063adf148afc))
* **okf:** give the pages a resource, so the bundle is a graph ([#354](https://github.com/honua-io/honua-sdk-dotnet/issues/354)) ([7021fb2](https://github.com/honua-io/honua-sdk-dotnet/commit/7021fb2fd57fbae8cbb7761db54e74f4def511d3))
* **quickstart:** make the seven steps compile, install, and reach the server ([#348](https://github.com/honua-io/honua-sdk-dotnet/issues/348)) ([f0bfb0b](https://github.com/honua-io/honua-sdk-dotnet/commit/f0bfb0bb47ecf6a7ae0ba463d844d6df55f1f49e))
* **readme:** state what nuget.org publication still waits on ([#351](https://github.com/honua-io/honua-sdk-dotnet/issues/351)) ([5d220d1](https://github.com/honua-io/honua-sdk-dotnet/commit/5d220d1df54952f3f4c338013eaf43654ee9cda7))
* record accepted 2026.1 source-import support limits ([#397](https://github.com/honua-io/honua-sdk-dotnet/issues/397)) ([09d86ac](https://github.com/honua-io/honua-sdk-dotnet/commit/09d86ac78506b1b0e3ff9968f056055355721bd9))
* record certification image provenance ([40751bc](https://github.com/honua-io/honua-sdk-dotnet/commit/40751bc1b83f36c660f929738528eee3d4403e96))
* refresh agent guidance and generated fleet rules ([#532](https://github.com/honua-io/honua-sdk-dotnet/issues/532)) ([d9a4437](https://github.com/honua-io/honua-sdk-dotnet/commit/d9a4437b2032450dbcf09963c1bb514884dbad56))
* repair browser support link in SDK sequencing guide ([#533](https://github.com/honua-io/honua-sdk-dotnet/issues/533)) ([25d3573](https://github.com/honua-io/honua-sdk-dotnet/commit/25d357388591569614a98b21612691afc10dd66f))
* repair hosted API reference links ([#535](https://github.com/honua-io/honua-sdk-dotnet/issues/535)) ([b5df735](https://github.com/honua-io/honua-sdk-dotnet/commit/b5df735229c1a1cde365e6b6ff02ec74c60ee786))
* replace archived honua-server-admin with honua-console in AGENTS.md ([#271](https://github.com/honua-io/honua-sdk-dotnet/issues/271)) ([#283](https://github.com/honua-io/honua-sdk-dotnet/issues/283)) ([319f524](https://github.com/honua-io/honua-sdk-dotnet/commit/319f524018a940edc0c38d95c0351fd0a7dfa463))
* **review:** Clean Code review guidelines and the clean-code PR check ([#495](https://github.com/honua-io/honua-sdk-dotnet/issues/495)) ([668e37d](https://github.com/honua-io/honua-sdk-dotnet/commit/668e37d89829c2172227dcfc9caa4c2de45d3470))
* stop the install steps from using the feed alias they warn against ([#353](https://github.com/honua-io/honua-sdk-dotnet/issues/353)) ([6ba49ec](https://github.com/honua-io/honua-sdk-dotnet/commit/6ba49ec32ea846c64bc2094807761d4884dbc4bf))
* update README with ApplyEdits, retry, streaming examples ([eb26619](https://github.com/honua-io/honua-sdk-dotnet/commit/eb26619e1937ae4368b37ff0e2610475b593a560))

## [3.0.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v3.0.0...dotnet-sdk-v3.0.1) (2026-11-15)


### Bug Fixes

* **docs:** report published .NET SDK availability ([#536](https://github.com/honua-io/honua-sdk-dotnet/issues/536)) ([6630054](https://github.com/honua-io/honua-sdk-dotnet/commit/6630054f356b14afbfabb5ec59672610d02ee03c))
* **geoservices:** route and certify geometry operations ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([#541](https://github.com/honua-io/honua-sdk-dotnet/issues/541)) ([8c9abc1](https://github.com/honua-io/honua-sdk-dotnet/commit/8c9abc18e80b71065f7ec66472b3df46b5a04406))


### Documentation

* align authentication retry guidance with transport policies ([#539](https://github.com/honua-io/honua-sdk-dotnet/issues/539)) ([ac4cd6f](https://github.com/honua-io/honua-sdk-dotnet/commit/ac4cd6fc085c57f74cc4bc5f7bc5b9b70792c59d))
* correct standalone geofencing examples ([#542](https://github.com/honua-io/honua-sdk-dotnet/issues/542)) ([45487b2](https://github.com/honua-io/honua-sdk-dotnet/commit/45487b2218a598d73ba14c0113ba1b90c8a05e45))
* repair browser support link in SDK sequencing guide ([#533](https://github.com/honua-io/honua-sdk-dotnet/issues/533)) ([25d3573](https://github.com/honua-io/honua-sdk-dotnet/commit/25d357388591569614a98b21612691afc10dd66f))
* repair hosted API reference links ([#535](https://github.com/honua-io/honua-sdk-dotnet/issues/535)) ([b5df735](https://github.com/honua-io/honua-sdk-dotnet/commit/b5df735229c1a1cde365e6b6ff02ec74c60ee786))

## [3.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v2.2.0...dotnet-sdk-v3.0.0) (2026-11-14)


### ⚠ BREAKING CHANGES

* **studio:** renamed public API with no aliases. Honua.Sdk.Studio: CapabilityManifest.HasPackageFamily -> SupportsContentKind, IHonuaStudioPackageClient.GetContentItemPointersAsync and HonuaStudioPackageClient.GetContentItemPointersAsync -> GetContentPointersAsync. Honua.Sdk.Abstractions: HonuaAnalysisResultPackage.MapPackageId -> MapId, HonuaAnalysisResultPackage.AppPackageId -> AppId, HonuaMapEmbedSection.MapPackageUri -> MapUri. JSON field names are unchanged.

### Features

* **admin:** expose API-key management contracts ([c5fe9d9](https://github.com/honua-io/honua-sdk-dotnet/commit/c5fe9d9e20852b336df76087ad7786371d79e8e6))
* **admin:** expose API-key management contracts ([#530](https://github.com/honua-io/honua-sdk-dotnet/issues/530)) ([5b747f2](https://github.com/honua-io/honua-sdk-dotnet/commit/5b747f2271107d43c7fed368c8e3d816147816c9))
* **studio:** adopt the Honua vocabulary and a retired-term guard ([#521](https://github.com/honua-io/honua-sdk-dotnet/issues/521)) ([7511d7b](https://github.com/honua-io/honua-sdk-dotnet/commit/7511d7b6fa54d1aa0a9b4faae8454345b5fa6bc8))
* support .NET 10 and .NET 11 library targets ([#529](https://github.com/honua-io/honua-sdk-dotnet/issues/529)) ([9c2e000](https://github.com/honua-io/honua-sdk-dotnet/commit/9c2e000177c4bcb5fbb4f46a863a9f3ae7a245c7))


### Bug Fixes

* **build:** keep NuGet audit advisories as warnings, never restore errors ([#522](https://github.com/honua-io/honua-sdk-dotnet/issues/522)) ([54afed8](https://github.com/honua-io/honua-sdk-dotnet/commit/54afed880aca5cd4a54e876e61020cf811652b35))
* **certification:** refresh API-key operation ledger ([#530](https://github.com/honua-io/honua-sdk-dotnet/issues/530)) ([d6e467a](https://github.com/honua-io/honua-sdk-dotnet/commit/d6e467afa073b316b1f051b55da228ddfa8a84d2))
* **ci:** authenticate release PRs with the bot App ([#526](https://github.com/honua-io/honua-sdk-dotnet/issues/526)) ([c2cf645](https://github.com/honua-io/honua-sdk-dotnet/commit/c2cf6458ff71839616f945a4f44d9ffc9b27c20d))


### Documentation

* lead customer migrations with gRPC and cloud-native files ([#528](https://github.com/honua-io/honua-sdk-dotnet/issues/528)) ([364ba97](https://github.com/honua-io/honua-sdk-dotnet/commit/364ba97ea35d3253a6342aca99b49521add7df44))
* refresh agent guidance and generated fleet rules ([#532](https://github.com/honua-io/honua-sdk-dotnet/issues/532)) ([d9a4437](https://github.com/honua-io/honua-sdk-dotnet/commit/d9a4437b2032450dbcf09963c1bb514884dbad56))

## [2.2.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v2.1.0...dotnet-sdk-v2.2.0) (2026-11-08)


### Features

* **admin:** manage Folders and accept compatible nightly servers ([#511](https://github.com/honua-io/honua-sdk-dotnet/issues/511)) ([9a73f61](https://github.com/honua-io/honua-sdk-dotnet/commit/9a73f6143375ca32fbe3f056dd508f985574929e))


### Bug Fixes

* **build:** pin patched .NET native toolchain ([#510](https://github.com/honua-io/honua-sdk-dotnet/issues/510)) ([01371ae](https://github.com/honua-io/honua-sdk-dotnet/commit/01371ae9983c2a665e6db596aff15bc981d22431))

## [2.1.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v2.0.0...dotnet-sdk-v2.1.0) (2026-11-07)


### Features

* **admin:** page the service and layer lists ([#497](https://github.com/honua-io/honua-sdk-dotnet/issues/497)) ([7fd7990](https://github.com/honua-io/honua-sdk-dotnet/commit/7fd7990d4dbc34a7168f6f5e1e94f53f8b44aafe))


### Bug Fixes

* validate candidate-cut hours before calendar parsing ([#502](https://github.com/honua-io/honua-sdk-dotnet/issues/502)) ([626ecb3](https://github.com/honua-io/honua-sdk-dotnet/commit/626ecb34ee2c372272f21e651911256fc3eaf59f))

## [2.0.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.13.1...dotnet-sdk-v2.0.0) (2026-11-04)


### ⚠ BREAKING CHANGES

* renamed public API with no aliases. Honua.Sdk.GeoServices: ArcGisServiceRoot -> GeoServicesServiceRoot, ArcGisServiceType -> GeoServicesServiceType, ArcGisCredentialMode -> GeoServicesCredentialMode, ArcGisSourceCredential -> GeoServicesSourceCredential, ArcGisSourceCredentialHandler -> GeoServicesSourceCredentialHandler. Honua.Sdk.Geometry: EsriJsonVectorPayloadReader -> GeoServicesJsonVectorPayloadReader, VectorPayloadFormat.EsriJson and FeatureGeometryFormat.EsriJson -> GeoServicesJson. The default migration sourceKind is geoservices-rest. Requires a Honua Server build that includes the GeoServices REST migration API rename.
* **geoservices:** GeoServices source credentials (Token, Basic, Bearer, or a token or bearer provider) are no longer sent over plain http:// to non-loopback hosts; such requests throw InvalidOperationException, and a plain-HTTP non-loopback SourceBaseAddress throws HonuaConfigurationException at construction. Credentials are also no longer attached to requests outside the source origin. On desktop and server runtimes the default inner handler does not follow redirects; on browser/WASM the browser controls redirects. Use an https:// source (or a loopback host for local development) and set SourceBaseAddress.

### Features

* **ogc:** add an OGC API Tiles client ([#484](https://github.com/honua-io/honua-sdk-dotnet/issues/484)) ([59b8be4](https://github.com/honua-io/honua-sdk-dotnet/commit/59b8be4ddb703e1e94cd6aa8d6f78b0444fc4a9d))
* rename GeoServices REST SDK API identifiers ([#488](https://github.com/honua-io/honua-sdk-dotnet/issues/488)) ([be03533](https://github.com/honua-io/honua-sdk-dotnet/commit/be035331267355a06c401bcc91466856794c4802))


### Bug Fixes

* **certification:** accept the nightly dispatch id and bind producer_run into executed receipts ([#475](https://github.com/honua-io/honua-sdk-dotnet/issues/475)) ([817ca26](https://github.com/honua-io/honua-sdk-dotnet/commit/817ca2620d6d7e276fa2c878d4b724b125e01376))
* **certification:** apply the sdk-protocol overlay before release operations ([#483](https://github.com/honua-io/honua-sdk-dotnet/issues/483)) ([1da6ed4](https://github.com/honua-io/honua-sdk-dotnet/commit/1da6ed49b2e17ed48f6759353999e3c669560c78))
* **certification:** boot release certification with licensing disabled ([e7319e7](https://github.com/honua-io/honua-sdk-dotnet/commit/e7319e7ddc38aa7d5ad12549338fe4746a508f76))
* **certification:** boot release certification with licensing disabled ([b7ba420](https://github.com/honua-io/honua-sdk-dotnet/commit/b7ba420d711e99ffb27848c413b09fbb92cf554c))
* **certification:** certify the installed package's operations and keep unrun fixture rows as skips ([#471](https://github.com/honua-io/honua-sdk-dotnet/issues/471)) ([c49fb4c](https://github.com/honua-io/honua-sdk-dotnet/commit/c49fb4cda2fbb035c8c2cf0b0cd8b720ac5f4c99)), closes [#456](https://github.com/honua-io/honua-sdk-dotnet/issues/456)
* **certification:** read row licensing from the pinned catalog and pin honua-release trunk ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([fb2bb4f](https://github.com/honua-io/honua-sdk-dotnet/commit/fb2bb4fde31328b650f6a2865b65a8dfe88ac14b))
* **certification:** refuse a pass for governed rows with no executing test ([#482](https://github.com/honua-io/honua-sdk-dotnet/issues/482)) ([44d5ebd](https://github.com/honua-io/honua-sdk-dotnet/commit/44d5ebd903caf95144b340235608ff9c0f13ed3f))
* **certification:** run the trunk harness against the dispatched pinned package ([#478](https://github.com/honua-io/honua-sdk-dotnet/issues/478)) ([6226958](https://github.com/honua-io/honua-sdk-dotnet/commit/622695892bdcd9b1663025d2bf0af60aee7dc4cb))
* **geoservices:** refuse ArcGIS source credentials over plain HTTP and bind them to the source origin ([#470](https://github.com/honua-io/honua-sdk-dotnet/issues/470)) ([2121ab4](https://github.com/honua-io/honua-sdk-dotnet/commit/2121ab488c749af9541d3ddcfdf7df5bc23f3112))
* **sdk:** reject dot-segment route ids and keep each Console Share registration ([#480](https://github.com/honua-io/honua-sdk-dotnet/issues/480)) ([bda112f](https://github.com/honua-io/honua-sdk-dotnet/commit/bda112f68c8f2bbee8e803d8ad3e84e92ec59197))


### Documentation

* **agents:** cut AGENTS.md to a 75-line digest with fleet block v2 ([#463](https://github.com/honua-io/honua-sdk-dotnet/issues/463)) ([fce4f79](https://github.com/honua-io/honua-sdk-dotnet/commit/fce4f79b90d2f41dbe5870ea2305cd62b0db0172))
* **agents:** replace shared dev-environment rules with generated fleet block ([#461](https://github.com/honua-io/honua-sdk-dotnet/issues/461)) ([8e718df](https://github.com/honua-io/honua-sdk-dotnet/commit/8e718df139b45d6abaf46ca566eba5088c683c77))
* **review:** Clean Code review guidelines and the clean-code PR check ([#495](https://github.com/honua-io/honua-sdk-dotnet/issues/495)) ([668e37d](https://github.com/honua-io/honua-sdk-dotnet/commit/668e37d89829c2172227dcfc9caa4c2de45d3470))

## [1.13.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.13.0...dotnet-sdk-v1.13.1) (2026-10-25)


### Bug Fixes

* **certification:** require retained signed entitlement proof for licensed passes ([#460](https://github.com/honua-io/honua-sdk-dotnet/issues/460)) ([686d90b](https://github.com/honua-io/honua-sdk-dotnet/commit/686d90b01f0c351d498f1a6273bf82ed66d0cec8))
* **staging:** load ephemeral server from immutable candidate pins ([#458](https://github.com/honua-io/honua-sdk-dotnet/issues/458)) ([7582582](https://github.com/honua-io/honua-sdk-dotnet/commit/7582582155cbdcb8d053cac04bcbb1caf78de3fc))

## [1.13.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.12.0...dotnet-sdk-v1.13.0) (2026-10-24)


### Features

* **admin:** surface migration fidelity verdicts ([#447](https://github.com/honua-io/honua-sdk-dotnet/issues/447)) ([e417b19](https://github.com/honua-io/honua-sdk-dotnet/commit/e417b19f334715a2940a38d3fef36e5862e00129))
* **processes:** add bounded execution helpers and buffer clip example ([#452](https://github.com/honua-io/honua-sdk-dotnet/issues/452)) ([43a2ca7](https://github.com/honua-io/honua-sdk-dotnet/commit/43a2ca765828a8ccc6c1d766456ed41c54700348))


### Bug Fixes

* **admin:** enforce the declared first-release server floor ([#457](https://github.com/honua-io/honua-sdk-dotnet/issues/457)) ([d37bc5e](https://github.com/honua-io/honua-sdk-dotnet/commit/d37bc5eede247d48b18158fe74072d3c0389382e))
* bind certification to candidate cuts and published package identity ([#450](https://github.com/honua-io/honua-sdk-dotnet/issues/450)) ([fa2a66f](https://github.com/honua-io/honua-sdk-dotnet/commit/fa2a66ff0d5162fc44f3edcf52ec0356fa048252))
* **certification:** align the certify pin with the release manifest ([#449](https://github.com/honua-io/honua-sdk-dotnet/issues/449)) ([c49039f](https://github.com/honua-io/honua-sdk-dotnet/commit/c49039f1e2cb0722324281e8cfd06d7dc6b8f639)), closes [#308](https://github.com/honua-io/honua-sdk-dotnet/issues/308)
* **conformance:** migrate honua-server before applying the canary seed ([#451](https://github.com/honua-io/honua-sdk-dotnet/issues/451)) ([fd350a4](https://github.com/honua-io/honua-sdk-dotnet/commit/fd350a4998c1b657fcfba3e61265ab0f7678b7c1))


### Documentation

* **examples:** remove stale mobile delivery claims ([#453](https://github.com/honua-io/honua-sdk-dotnet/issues/453)) ([1647862](https://github.com/honua-io/honua-sdk-dotnet/commit/16478622a4855a79f3c8de61bf2828f94fc25978))

## [1.12.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.11.1...dotnet-sdk-v1.12.0) (2026-10-19)


### Features

* **geoservices:** expose explicit true-curve query requests ([#434](https://github.com/honua-io/honua-sdk-dotnet/issues/434)) ([fee0ff7](https://github.com/honua-io/honua-sdk-dotnet/commit/fee0ff7c7b21b79bfa7157b13301dd0fe81d165f))


### Bug Fixes

* **certification:** bind .NET receipt v2 to immutable governed context ([#435](https://github.com/honua-io/honua-sdk-dotnet/issues/435)) ([76a8064](https://github.com/honua-io/honua-sdk-dotnet/commit/76a80648176465a193b6442ca1ddf5ec839fa9f0))
* **ci:** pin and verify the SDK workload manifest tuple ([#444](https://github.com/honua-io/honua-sdk-dotnet/issues/444)) ([76adb74](https://github.com/honua-io/honua-sdk-dotnet/commit/76adb747eb783401bcd708c5579a0927a130196e))
* **ci:** verify managed release PRs through eligible readiness events ([#442](https://github.com/honua-io/honua-sdk-dotnet/issues/442)) ([2c7ea5f](https://github.com/honua-io/honua-sdk-dotnet/commit/2c7ea5f9dd46749b2aaaf726067411fa8493deec))
* **sdk:** harden query errors and release lock refresh ([3495df6](https://github.com/honua-io/honua-sdk-dotnet/commit/3495df6a933c0fbba6aa1d7ee18a29339c7d5d29))

## [1.11.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.11.0...dotnet-sdk-v1.11.1) (2026-10-13)


### Bug Fixes

* **sdk:** align discovery and publication clients ([#408](https://github.com/honua-io/honua-sdk-dotnet/issues/408), [#410](https://github.com/honua-io/honua-sdk-dotnet/issues/410), [#411](https://github.com/honua-io/honua-sdk-dotnet/issues/411)) ([#424](https://github.com/honua-io/honua-sdk-dotnet/issues/424)) ([02d233e](https://github.com/honua-io/honua-sdk-dotnet/commit/02d233e56c502b86c23f688bcb27e115265d6c3c))

## [1.11.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.10.4...dotnet-sdk-v1.11.0) (2026-10-11)


### Features

* **release:** declare the honua-server capability baseline ([#427](https://github.com/honua-io/honua-sdk-dotnet/issues/427)) ([8d530e1](https://github.com/honua-io/honua-sdk-dotnet/commit/8d530e1c3938adbd5fea6b8dc031a0d7bafdf6f5))
* **studio:** contentHashInput on version reads and publicationUrl on publish requests ([#425](https://github.com/honua-io/honua-sdk-dotnet/issues/425)) ([ce5635d](https://github.com/honua-io/honua-sdk-dotnet/commit/ce5635d6fa7d7a4b231a9c2dadc73e89ea711889))

## [1.10.4](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.10.3...dotnet-sdk-v1.10.4) (2026-10-06)


### Bug Fixes

* **certification:** follow the published Honua.Sdk pin ([#420](https://github.com/honua-io/honua-sdk-dotnet/issues/420)) ([1ebbf26](https://github.com/honua-io/honua-sdk-dotnet/commit/1ebbf26190cf2b15441bdfd83e4fb3f074ac26b5))

## [1.10.3](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.10.2...dotnet-sdk-v1.10.3) (2026-10-05)


### Bug Fixes

* **certification:** pin the certified SDK package and server candidate in one file ([#412](https://github.com/honua-io/honua-sdk-dotnet/issues/412)) ([dfcb83f](https://github.com/honua-io/honua-sdk-dotnet/commit/dfcb83f64df66ffd35858656a08af106f349d656))
* **offline:** preserve replica download edits and applied generations ([#416](https://github.com/honua-io/honua-sdk-dotnet/issues/416)) ([c4c106e](https://github.com/honua-io/honua-sdk-dotnet/commit/c4c106e9a87869d2cc080a26a1063d5898108080))
* **sdk:** bound REST attempt timeouts through the response body ([#417](https://github.com/honua-io/honua-sdk-dotnet/issues/417)) ([dde57dc](https://github.com/honua-io/honua-sdk-dotnet/commit/dde57dc3d5cfe27d62f1d9c61fd25b17994ddad6))

## [1.10.2](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.10.1...dotnet-sdk-v1.10.2) (2026-10-04)


### Documentation

* make the getting-started blocks run against the 2026.1 candidate ([#409](https://github.com/honua-io/honua-sdk-dotnet/issues/409)) ([38edc98](https://github.com/honua-io/honua-sdk-dotnet/commit/38edc9827431d991c633ce7b9ea74ecae309a14f)), closes [#407](https://github.com/honua-io/honua-sdk-dotnet/issues/407)
* record accepted 2026.1 source-import support limits ([#397](https://github.com/honua-io/honua-sdk-dotnet/issues/397)) ([09d86ac](https://github.com/honua-io/honua-sdk-dotnet/commit/09d86ac78506b1b0e3ff9968f056055355721bd9))

## [1.10.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.10.0...dotnet-sdk-v1.10.1) (2026-09-29)


### Bug Fixes

* **certification:** bind the attested 2026.1 candidate and govern fixture gaps ([#318](https://github.com/honua-io/honua-sdk-dotnet/issues/318)) ([3e47aa1](https://github.com/honua-io/honua-sdk-dotnet/commit/3e47aa15723ab1a3b2c5e83da13f8360c295a88d))
* **certification:** exercise FeatureServer edits with disabled licensing ([#321](https://github.com/honua-io/honua-sdk-dotnet/issues/321)) ([af8f131](https://github.com/honua-io/honua-sdk-dotnet/commit/af8f1311f6df3fcb5201779f9d40b26fc4ced416))


### Documentation

* correct stable package feed availability ([#392](https://github.com/honua-io/honua-sdk-dotnet/issues/392)) ([35c979a](https://github.com/honua-io/honua-sdk-dotnet/commit/35c979aef504a052466a26f68c10cc9ea348b017))

## [1.10.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.9.0...dotnet-sdk-v1.10.0) (2026-09-25)


### Features

* **studio:** support governed publication and exact content pointers ([#390](https://github.com/honua-io/honua-sdk-dotnet/issues/390)) ([ded4f41](https://github.com/honua-io/honua-sdk-dotnet/commit/ded4f41e4eba590cb3e57b2e0808449d09872c3e))

## [1.9.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.8.0...dotnet-sdk-v1.9.0) (2026-09-25)


### Features

* **geoservices:** preserve raw source metadata through bounded SDK reads ([#389](https://github.com/honua-io/honua-sdk-dotnet/issues/389)) ([c9d31fd](https://github.com/honua-io/honua-sdk-dotnet/commit/c9d31fd73440bebfb0c6f838efc94e5310153b51))
* **geoservices:** type the remaining GeoServices REST importer layer and service members ([#379](https://github.com/honua-io/honua-sdk-dotnet/issues/379)) ([3165cd5](https://github.com/honua-io/honua-sdk-dotnet/commit/3165cd5a1c8532a50f8107019a7b060f03f47f72))


### Bug Fixes

* **ci:** prefer the installed SDK version for release validation ([#388](https://github.com/honua-io/honua-sdk-dotnet/issues/388)) ([bba38f5](https://github.com/honua-io/honua-sdk-dotnet/commit/bba38f5e8cab0417120d283a901f2020e3920362))
* **geoservices:** preserve nullable/editable tri-state and WKT on FeatureServerField/FeatureServerSpatialReference ([#383](https://github.com/honua-io/honua-sdk-dotnet/issues/383)) ([868502d](https://github.com/honua-io/honua-sdk-dotnet/commit/868502d9dcf00352abf969847cf9747916ae26ef))


### Documentation

* make the .NET quickstart's commands match what they do ([#384](https://github.com/honua-io/honua-sdk-dotnet/issues/384)) ([cb46778](https://github.com/honua-io/honua-sdk-dotnet/commit/cb46778f83ff9344e391cebd0f01203f0bd6f908))

## [1.8.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.7.0...dotnet-sdk-v1.8.0) (2026-09-16)


### Features

* **geoservices:** address arbitrary GeoServices REST source roots and bound source bodies ([#376](https://github.com/honua-io/honua-sdk-dotnet/issues/376)) ([40cb193](https://github.com/honua-io/honua-sdk-dotnet/commit/40cb1938a267a8cfba5dcdbb6152544e55871440))
* **geoservices:** certify lossless GeoServices REST source import on the 2026.1 candidate ([#372](https://github.com/honua-io/honua-sdk-dotnet/issues/372)) ([efaa836](https://github.com/honua-io/honua-sdk-dotnet/commit/efaa83644f1013e01aa59a28f0e1f1c6d52222b8))

## [1.7.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.6.4...dotnet-sdk-v1.7.0) (2026-09-14)


### Features

* **admin:** typed GeoServices/migration import lifecycle client ([#342](https://github.com/honua-io/honua-sdk-dotnet/issues/342)) ([9af4d40](https://github.com/honua-io/honua-sdk-dotnet/commit/9af4d40259084056e6c903791bb48c0c1cea3234))
* **errors:** expose terminal failure receipts ([#333](https://github.com/honua-io/honua-sdk-dotnet/issues/333)) ([#335](https://github.com/honua-io/honua-sdk-dotnet/issues/335)) ([d92efe9](https://github.com/honua-io/honua-sdk-dotnet/commit/d92efe92c1a6c8b8542aff7ab486d9391cdd8b07))
* **geoservices:** close source-client fidelity and completeness gaps for GeoServices REST import ([#343](https://github.com/honua-io/honua-sdk-dotnet/issues/343)) ([0d2a5ea](https://github.com/honua-io/honua-sdk-dotnet/commit/0d2a5ea8d7859ea670fab49e69d1f8d2a09d7524))


### Bug Fixes

* **capabilities:** preserve lifecycle governance fields ([#330](https://github.com/honua-io/honua-sdk-dotnet/issues/330)) ([28c4a03](https://github.com/honua-io/honua-sdk-dotnet/commit/28c4a03156636ff800f2d1c79e76c15cd4df69b8))
* **ci:** dispatch the publish after release-please cuts a tag ([#367](https://github.com/honua-io/honua-sdk-dotnet/issues/367)) ([4b87045](https://github.com/honua-io/honua-sdk-dotnet/commit/4b87045220b3946dd492717db0cb634d3cbcbd0b))
* **ci:** stop the publish smoke test referencing itself ([#364](https://github.com/honua-io/honua-sdk-dotnet/issues/364)) ([1f2f8a6](https://github.com/honua-io/honua-sdk-dotnet/commit/1f2f8a6bda0dfd01b6be6aed2985a82a1b5c6e21))
* preserve governed lineage in feature events ([#334](https://github.com/honua-io/honua-sdk-dotnet/issues/334)) ([#336](https://github.com/honua-io/honua-sdk-dotnet/issues/336)) ([bcbddb7](https://github.com/honua-io/honua-sdk-dotnet/commit/bcbddb798b618872f3aeb8d4e432121f2ab074fb))
* **security:** exclude generated CodeQL sources and lock release smoke restore ([#337](https://github.com/honua-io/honua-sdk-dotnet/issues/337)) ([49007ec](https://github.com/honua-io/honua-sdk-dotnet/commit/49007ec27649efb31d34fb1edf3f77f9e2d1165c))
* use Path.Join for the conformance fixture path ([#368](https://github.com/honua-io/honua-sdk-dotnet/issues/368)) ([5dc8374](https://github.com/honua-io/honua-sdk-dotnet/commit/5dc8374cd980973528cb0204b451747b47bb9afa))


### Documentation

* **admin:** correct the service-protocol list from 5 values to 19 ([#345](https://github.com/honua-io/honua-sdk-dotnet/issues/345)) ([49160ba](https://github.com/honua-io/honua-sdk-dotnet/commit/49160baa07fd94dd7f47c33844256834374cc75d))
* nuget.org is the current channel, not a plan ([#369](https://github.com/honua-io/honua-sdk-dotnet/issues/369)) ([ef90ce2](https://github.com/honua-io/honua-sdk-dotnet/commit/ef90ce273fb218244eef32ab60c0937f30c8f865))

## [1.6.4](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.6.3...dotnet-sdk-v1.6.4) (2026-09-12)


### Bug Fixes

* **ci:** pin NuGet/login to a SHA that exists ([#360](https://github.com/honua-io/honua-sdk-dotnet/issues/360)) ([45c4bef](https://github.com/honua-io/honua-sdk-dotnet/commit/45c4bef8c54e45c93d8f5d3d493cfa25ca4f5fca))

## [1.6.3](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.6.2...dotnet-sdk-v1.6.3) (2026-09-12)


### Bug Fixes

* **ci:** ask the ephemeral server for WFS at the route it actually serves ([#355](https://github.com/honua-io/honua-sdk-dotnet/issues/355))
* **ci:** point the staging gRPC client at the h2c endpoint ([#357](https://github.com/honua-io/honua-sdk-dotnet/issues/357))
* stop the install steps from using the feed alias they warn against ([#353](https://github.com/honua-io/honua-sdk-dotnet/issues/353))

## [1.6.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.6.0...dotnet-sdk-v1.6.1) (2026-08-24)


### Bug Fixes

* address certification evidence by digest ([328b0a6](https://github.com/honua-io/honua-sdk-dotnet/commit/328b0a670453a59d5d42fe80e26f8e75ecde712c))
* align certification pin and mutation facets ([b06da18](https://github.com/honua-io/honua-sdk-dotnet/commit/b06da18db76b213e9ba8f537d2b9ec05dd8ddc14))
* align conformance fixture contract ([4946d6c](https://github.com/honua-io/honua-sdk-dotnet/commit/4946d6c1607a5970a711a766e44e1383f60dd005))
* align SDK with current gRPC contract ([c93fdf3](https://github.com/honua-io/honua-sdk-dotnet/commit/c93fdf32549f978e4ad99dbefcc64bfe150de051))
* assign certification gap owners precisely ([5b10e76](https://github.com/honua-io/honua-sdk-dotnet/commit/5b10e7661c6e5db582d2810c8a753799aae48a26))
* bind certification to concrete clients ([110ad58](https://github.com/honua-io/honua-sdk-dotnet/commit/110ad581a5c838c36726c9775f6523a065db8182))
* **certification:** align evidence with release ledger ([573c541](https://github.com/honua-io/honua-sdk-dotnet/commit/573c5416ffa982ebf97b331d34b1d9c8721931a1))
* **certification:** catalog concrete SDK extensions ([0b81b91](https://github.com/honua-io/honua-sdk-dotnet/commit/0b81b9190d208cdacbc5b12005e5eabe77731eec))
* **certification:** catalog concrete typed clients ([26c1d5e](https://github.com/honua-io/honua-sdk-dotnet/commit/26c1d5eb3547c0c3f34596a3015a8b4e7f21b7e4))
* **certification:** classify replica unregister mutation ([92be47e](https://github.com/honua-io/honua-sdk-dotnet/commit/92be47e362a5cddb6eebfbcfbc10e3bf2b2af524))
* **certification:** enumerate replica client semantics ([5673a41](https://github.com/honua-io/honua-sdk-dotnet/commit/5673a41ed169e4cc6d86819d1257bccbbb3ca2b9))
* **certification:** include default SDK operations ([126a4e3](https://github.com/honua-io/honua-sdk-dotnet/commit/126a4e372da02d0e9793a93657be263cb11679b4))
* **certification:** preserve exact SDK operations ([4b00c52](https://github.com/honua-io/honua-sdk-dotnet/commit/4b00c5209106abb3c7b9b2997da97f5b207565d9))
* **certification:** read OCI image creation timestamp ([bc5ffea](https://github.com/honua-io/honua-sdk-dotnet/commit/bc5ffea6ece02e5d7b414fbb343639058f75dbb2))
* **certification:** verify SDK evidence provenance ([f966929](https://github.com/honua-io/honua-sdk-dotnet/commit/f966929509f1df4f8127118afe8537433bd50933))
* certify SDK version changes ([b80255b](https://github.com/honua-io/honua-sdk-dotnet/commit/b80255b0660eacfd6c4945d3755f8dda7faa79c4))
* classify explicit pagination operations ([613945f](https://github.com/honua-io/honua-sdk-dotnet/commit/613945f2e4e0aa7e8160e5244506e34aa54161ee))
* close SDK certification evidence gaps ([3ed4401](https://github.com/honua-io/honua-sdk-dotnet/commit/3ed4401efa14a8a966a5b553b3df7f5cd235e01b))
* **conformance:** unbind the moving canary from trunk HEAD's build verdict ([#302](https://github.com/honua-io/honua-sdk-dotnet/issues/302)) ([a5fb6f5](https://github.com/honua-io/honua-sdk-dotnet/commit/a5fb6f54a34524ea19e9e635e4c6aa258aec11c5)), closes [#300](https://github.com/honua-io/honua-sdk-dotnet/issues/300)
* **conformance:** unblock the compatibility canary and separate harness failures from drift ([#299](https://github.com/honua-io/honua-sdk-dotnet/issues/299)) ([dfb3cb2](https://github.com/honua-io/honua-sdk-dotnet/commit/dfb3cb2f65331354705aa5a4bc66710208f50a13))
* embed canonical TRX evidence receipts ([70a3916](https://github.com/honua-io/honua-sdk-dotnet/commit/70a39167d29645d07eea291dc0ee74998c436437))
* emit bound certification receipts ([9c37eb4](https://github.com/honua-io/honua-sdk-dotnet/commit/9c37eb43f8f72271773925a7e5c8aa035392b4d8))
* emit digest-bound SDK evidence ([40de842](https://github.com/honua-io/honua-sdk-dotnet/commit/40de842292eaef19afacf6a7f83a150fb9de6e0c))
* emit federated certification fragments ([2e6f4fe](https://github.com/honua-io/honua-sdk-dotnet/commit/2e6f4feed87268943eaa7ea75a016fa9c03bb354))
* honor gRPC paging and typed JSON ([5876dee](https://github.com/honua-io/honua-sdk-dotnet/commit/5876dee16f7576d56e97b700f4f6895d02a462fe))
* map explicit source facade certification ([d490284](https://github.com/honua-io/honua-sdk-dotnet/commit/d490284474d859b559b87a8f5aaa146da31b30c4))
* preserve certification gap ownership ([f351a03](https://github.com/honua-io/honua-sdk-dotnet/commit/f351a031b0a2cc7fce5d41021a84e00b52ca1a27))
* preserve mutation certification facets ([70c0b38](https://github.com/honua-io/honua-sdk-dotnet/commit/70c0b380539684121919ea2549ee6ae9741d6a81))
* promote compatible conformance pins ([3573416](https://github.com/honua-io/honua-sdk-dotnet/commit/35734167fa120d12af2aa3ae872c2a7a4dc698f2))
* restore catalog service discovery ([#313](https://github.com/honua-io/honua-sdk-dotnet/issues/313)) ([3d72952](https://github.com/honua-io/honua-sdk-dotnet/commit/3d729520f1e9139f3d368235d0f87630fec027db))
* restrict pagination certification facets ([7514483](https://github.com/honua-io/honua-sdk-dotnet/commit/75144832b7c4dc648c257a351a6031b61f688b8c))
* retain SDK source identity ([25438bc](https://github.com/honua-io/honua-sdk-dotnet/commit/25438bc8b138c61fd2442e524afbbf9fddadc852))
* separate certification scope from outcomes ([6c1e2e4](https://github.com/honua-io/honua-sdk-dotnet/commit/6c1e2e405b1fdc1a9eaf4f42533d1c230abb13ad))


### Documentation

* record certification image provenance ([40751bc](https://github.com/honua-io/honua-sdk-dotnet/commit/40751bc1b83f36c660f929738528eee3d4403e96))

## [1.6.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.5.0...dotnet-sdk-v1.6.0) (2026-08-05)


### Features

* **cli:** add support-safe doctor bundles ([#258](https://github.com/honua-io/honua-sdk-dotnet/issues/258)) ([#269](https://github.com/honua-io/honua-sdk-dotnet/issues/269)) ([4de2e19](https://github.com/honua-io/honua-sdk-dotnet/commit/4de2e1979b0113a16875a06273b25704f3b8fd66))
* **coverage:** enforce entrypoint source-truth in sdk-coverage drift gate ([#282](https://github.com/honua-io/honua-sdk-dotnet/issues/282)) ([9cd511c](https://github.com/honua-io/honua-sdk-dotnet/commit/9cd511c913f18876e933848f162e762887886a57))
* **coverage:** sdk-coverage.v1.json per-capability coverage snapshot ([#273](https://github.com/honua-io/honua-sdk-dotnet/issues/273)) ([#274](https://github.com/honua-io/honua-sdk-dotnet/issues/274)) ([677372e](https://github.com/honua-io/honua-sdk-dotnet/commit/677372ebfad2908e375a5853e91db592d791d56b))


### Bug Fixes

* harden SDK compatibility and release gates ([#268](https://github.com/honua-io/honua-sdk-dotnet/issues/268)) ([fc23997](https://github.com/honua-io/honua-sdk-dotnet/commit/fc23997745a09f1c11fd3e77de52cf0c041b5441))
* integrate workflow and SDK audit fixes ([#255](https://github.com/honua-io/honua-sdk-dotnet/issues/255)) ([6da2ae6](https://github.com/honua-io/honua-sdk-dotnet/commit/6da2ae6b70649acbf910b0a85c1c7f27c18e2ceb))


### Documentation

* lead install docs with the working GitHub Packages channel ([#286](https://github.com/honua-io/honua-sdk-dotnet/issues/286)) ([ecc2ae8](https://github.com/honua-io/honua-sdk-dotnet/commit/ecc2ae842c84d006dc706ae1053b200783d071ea))
* replace archived honua-server-admin with honua-console in AGENTS.md ([#271](https://github.com/honua-io/honua-sdk-dotnet/issues/271)) ([#283](https://github.com/honua-io/honua-sdk-dotnet/issues/283)) ([319f524](https://github.com/honua-io/honua-sdk-dotnet/commit/319f524018a940edc0c38d95c0351fd0a7dfa463))

## [1.5.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.4.3...dotnet-sdk-v1.5.0) (2026-07-03)


### Features

* **admin,geoservices:** raster import client and vector error-envelope guard ([#249](https://github.com/honua-io/honua-sdk-dotnet/issues/249)) ([ad35d40](https://github.com/honua-io/honua-sdk-dotnet/commit/ad35d4022b08e2593751469dbef892ec2eeaf65b))
* **studio:** capability-manifest + Studio package-family clients (C1 remainder) ([#253](https://github.com/honua-io/honua-sdk-dotnet/issues/253)) ([52b1d4d](https://github.com/honua-io/honua-sdk-dotnet/commit/52b1d4dae5ab878d54dc7d28e060b0f91d8870b0))


### Bug Fixes

* **sdk:** close pagination open-redirect bypass and tighten error-model fidelity ([#246](https://github.com/honua-io/honua-sdk-dotnet/issues/246)) ([e243114](https://github.com/honua-io/honua-sdk-dotnet/commit/e2431146a1a628da553a40fc6516b9ce3a474a76))

## [1.4.3](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.4.2...dotnet-sdk-v1.4.3) (2026-06-28)


### Bug Fixes

* **catalogs:** keep following next-links across empty intermediate pages ([#242](https://github.com/honua-io/honua-sdk-dotnet/issues/242)) ([d522688](https://github.com/honua-io/honua-sdk-dotnet/commit/d5226883ac38a5abaec2067dcf15e95c8cdf6dc1))
* **example:** drain pending sync ops into a snapshot to honor retry backoff ([#244](https://github.com/honua-io/honua-sdk-dotnet/issues/244)) ([1bd0e2a](https://github.com/honua-io/honua-sdk-dotnet/commit/1bd0e2a93932ba056cb0a16e31218e24c845598b))
* **ogcfeatures:** map vector extension fallback failures to HonuaException ([#243](https://github.com/honua-io/honua-sdk-dotnet/issues/243)) ([a6fffce](https://github.com/honua-io/honua-sdk-dotnet/commit/a6fffced1eee30e0848e499bb2c9fe5568768f99))

## [1.4.2](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.4.1...dotnet-sdk-v1.4.2) (2026-06-28)


### Bug Fixes

* correct GML numeric typing and GeoServices polygon ring orientation ([#239](https://github.com/honua-io/honua-sdk-dotnet/issues/239)) ([96bd16d](https://github.com/honua-io/honua-sdk-dotnet/commit/96bd16d6913951bf81b818ed0989a32785ddcdb5))
* correct vendored proto license header to Apache-2.0 ([#240](https://github.com/honua-io/honua-sdk-dotnet/issues/240)) ([2308379](https://github.com/honua-io/honua-sdk-dotnet/commit/23083799d4ccb7dc4b56703e19855f18702376ee))
* harden auto-pagination handling and GeoServices error-code mapping ([#238](https://github.com/honua-io/honua-sdk-dotnet/issues/238)) ([6c34152](https://github.com/honua-io/honua-sdk-dotnet/commit/6c3415230eb58a6819963824c783ade7fae63135))

## [1.4.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.4.0...dotnet-sdk-v1.4.1) (2026-06-27)


### Bug Fixes

* **errors:** unify SDK error contract and stop bogus HttpStatusCode from GeoServices codes ([#235](https://github.com/honua-io/honua-sdk-dotnet/issues/235)) ([2896412](https://github.com/honua-io/honua-sdk-dotnet/commit/289641262232b25d9dbb711cf39cb6e18d9be3f6))
* **geoservices,ogc:** stream feature query/export responses and keep idempotent /query retryable ([#234](https://github.com/honua-io/honua-sdk-dotnet/issues/234)) ([f97c5cb](https://github.com/honua-io/honua-sdk-dotnet/commit/f97c5cb2a648087da2ec47f7c32cbe74c3bce3eb))

## [1.4.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.3.0...dotnet-sdk-v1.4.0) (2026-06-27)


### Features

* **geometry:** NTS-native feature geometry and client-side reprojection ([#218](https://github.com/honua-io/honua-sdk-dotnet/issues/218)) ([9978a71](https://github.com/honua-io/honua-sdk-dotnet/commit/9978a7102a3e82001042ab7e17b2a27804e0b016))
* **raster:** reach raster client via AddHonua DI and implement IHonuaRasterDataClient ([#220](https://github.com/honua-io/honua-sdk-dotnet/issues/220)) ([2333f3b](https://github.com/honua-io/honua-sdk-dotnet/commit/2333f3bee92bb7e09249096ebf83b742a40dee00))


### Bug Fixes

* pre-release audit S2 correctness fixes (auth, parser, gRPC datetime, docs) ([#229](https://github.com/honua-io/honua-sdk-dotnet/issues/229)) ([34c8d99](https://github.com/honua-io/honua-sdk-dotnet/commit/34c8d99cff05d1ff687d627eed7a53b3e008f716))
* **reliability:** scale resilience timeouts to budget; mark offline pull as full-refresh ([#231](https://github.com/honua-io/honua-sdk-dotnet/issues/231)) ([5961dba](https://github.com/honua-io/honua-sdk-dotnet/commit/5961dba45a5dc7f69251f312a24bd1ba0d0492b7))

## [1.3.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.2.1...dotnet-sdk-v1.3.0) (2026-06-24)


### Features

* **console-share:** add open-data (DCAT/STAC) SDK client; FeatureServer Multi* edit-projection tests ([#216](https://github.com/honua-io/honua-sdk-dotnet/issues/216)) ([5a96cba](https://github.com/honua-io/honua-sdk-dotnet/commit/5a96cba79373b8802f65a2a427e8fba9782c228f))
* **offline:** scope extractChanges by server generation ([#199](https://github.com/honua-io/honua-sdk-dotnet/issues/199)) ([b73a460](https://github.com/honua-io/honua-sdk-dotnet/commit/b73a460b21bcf98e4515073e4c203ff3e923284a))


### Bug Fixes

* **abstractions:** disable HTTP auto-redirect by default to stop X-API-Key leak ([#215](https://github.com/honua-io/honua-sdk-dotnet/issues/215)) ([130e4ef](https://github.com/honua-io/honua-sdk-dotnet/commit/130e4efef7f82dfc4dce66ced8cb9f3ffd2305a8))
* **abstractions:** resolve FeatureStreamEventBuffer completion/backpressure deadlocks ([#208](https://github.com/honua-io/honua-sdk-dotnet/issues/208)) ([34218ae](https://github.com/honua-io/honua-sdk-dotnet/commit/34218ae82c542ff89c1570425fd91becf5b64cbc)), closes [#201](https://github.com/honua-io/honua-sdk-dotnet/issues/201)
* **resilience:** correct default resilience config that broke clients on first use ([#212](https://github.com/honua-io/honua-sdk-dotnet/issues/212)) ([c97a9a9](https://github.com/honua-io/honua-sdk-dotnet/commit/c97a9a996c7efeacce8ce5201f106324918a8387)), closes [#200](https://github.com/honua-io/honua-sdk-dotnet/issues/200)

## [1.2.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.2.0...dotnet-sdk-v1.2.1) (2026-06-09)


### Documentation

* add OpenSSF Scorecard badge ([#193](https://github.com/honua-io/honua-sdk-dotnet/issues/193)) ([f46085f](https://github.com/honua-io/honua-sdk-dotnet/commit/f46085f52dca90261b122235a0caf84637644679))

## [1.2.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.1.0...dotnet-sdk-v1.2.0) (2026-06-03)


### Features

* **forms:** real expression engine for calculated, constraint, and relevance fields ([#189](https://github.com/honua-io/honua-sdk-dotnet/issues/189)) ([50eb982](https://github.com/honua-io/honua-sdk-dotnet/commit/50eb982e7772cdc066818627d6e1a49d87e16e3c))

## [1.1.0](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v1.0.0...dotnet-sdk-v1.1.0) (2026-06-02)


### Features

* .NET SDK sample app and staging integration test suite (#honua-sdk-dotnet-3) ([1d519b0](https://github.com/honua-io/honua-sdk-dotnet/commit/1d519b0b928bfb5626cc1c9af466d9a07abeaad8))
* .NET SDK: Console Studio package clients and validation responses ([#169](https://github.com/honua-io/honua-sdk-dotnet/issues/169)) ([#170](https://github.com/honua-io/honua-sdk-dotnet/issues/170)) ([28917d8](https://github.com/honua-io/honua-sdk-dotnet/commit/28917d8001dae6e5a1d2ae8cab260f2dfcf98394))
* **abstractions:** migrate provider-neutral request DTOs from honua-mobile ([#152](https://github.com/honua-io/honua-sdk-dotnet/issues/152)) ([890e1ee](https://github.com/honua-io/honua-sdk-dotnet/commit/890e1eefb5b152e7460ec7497f7a57d37d5e823e))
* add .NET compatibility baseline ([#14](https://github.com/honua-io/honua-sdk-dotnet/issues/14)) ([#17](https://github.com/honua-io/honua-sdk-dotnet/issues/17)) ([b71c696](https://github.com/honua-io/honua-sdk-dotnet/commit/b71c696d483c8b322cd46ecf1acf67a4429f7cdf))
* add .NET demo suite scaffold ([2e43860](https://github.com/honua-io/honua-sdk-dotnet/commit/2e4386077ccbffc3d2ed1ad92ebdf85a465a94a9))
* add advanced editing rule contracts ([#123](https://github.com/honua-io/honua-sdk-dotnet/issues/123)) ([c5c3256](https://github.com/honua-io/honua-sdk-dotnet/commit/c5c32567063d5a20fcc22ae1cdaf175796e8a135))
* add catalog discovery client ([#110](https://github.com/honua-io/honua-sdk-dotnet/issues/110)) ([b988c82](https://github.com/honua-io/honua-sdk-dotnet/commit/b988c8212a9ad04a0819c4454f4c932e5947c8ac))
* add feature rest parity knobs ([5d2c54c](https://github.com/honua-io/honua-sdk-dotnet/commit/5d2c54c57047caf723bfbc9b50a923471b27ba1d))
* add feature REST parity knobs ([e2e82da](https://github.com/honua-io/honua-sdk-dotnet/commit/e2e82da0afc0152b9a9c3c811eaea33adfeac16a))
* add feature stream contracts ([#111](https://github.com/honua-io/honua-sdk-dotnet/issues/111)) ([6b6e90a](https://github.com/honua-io/honua-sdk-dotnet/commit/6b6e90a692005f86d869d4c9b4c92a338fd48b2a))
* add field workflow SDK package ([#103](https://github.com/honua-io/honua-sdk-dotnet/issues/103)) ([83f2f35](https://github.com/honua-io/honua-sdk-dotnet/commit/83f2f35e990fc0d54ba71af6c70a6c49779b42dd))
* add host-neutral geofence evaluation ([#118](https://github.com/honua-io/honua-sdk-dotnet/issues/118)) ([f5e95b8](https://github.com/honua-io/honua-sdk-dotnet/commit/f5e95b8f6eec73dc71b1d6c9f71a1e02ed560fbb))
* add host-neutral plugin contracts ([#116](https://github.com/honua-io/honua-sdk-dotnet/issues/116)) ([2513c2c](https://github.com/honua-io/honua-sdk-dotnet/commit/2513c2ce9bd90f59fae6d3d56a8b7832b47dbab1))
* add HTTP retry with resilience handler for Admin and Geocoding clients ([546f221](https://github.com/honua-io/honua-sdk-dotnet/commit/546f22110050cb06fb659cea765e9cc4a5bd3df1))
* add observability and deploy control endpoints to admin client ([6dd0cdf](https://github.com/honua-io/honua-sdk-dotnet/commit/6dd0cdf4785f68e8445b2636452ce876aa1f5a42))
* add observability and deploy control endpoints to admin client ([02c4e04](https://github.com/honua-io/honua-sdk-dotnet/commit/02c4e04782fafa46a7fe0fd0e9c5153495c296be))
* add OGC API Records client ([#148](https://github.com/honua-io/honua-sdk-dotnet/issues/148)) ([59db134](https://github.com/honua-io/honua-sdk-dotnet/commit/59db1346cb793ceeac075a3e8dcb7767a7c0c88a))
* add OGC merge patch edit contracts ([#112](https://github.com/honua-io/honua-sdk-dotnet/issues/112)) ([0594ed3](https://github.com/honua-io/honua-sdk-dotnet/commit/0594ed32574a419c66cad53f2a8df88aaa8fd2ac))
* add planar geometry analysis helpers ([#114](https://github.com/honua-io/honua-sdk-dotnet/issues/114)) ([134f954](https://github.com/honua-io/honua-sdk-dotnet/commit/134f954cae4837e716faf84e85319860571438ae))
* add production auth provider hooks ([f1f6a3a](https://github.com/honua-io/honua-sdk-dotnet/commit/f1f6a3a8f2a149911576df27a3ccc3806ebd187d))
* add production auth provider hooks ([64c3d0f](https://github.com/honua-io/honua-sdk-dotnet/commit/64c3d0f2e857934f202de79596c6aa319931a116))
* add raster elevation enrichment contracts ([#125](https://github.com/honua-io/honua-sdk-dotnet/issues/125)) ([cf3a7e3](https://github.com/honua-io/honua-sdk-dotnet/commit/cf3a7e3ec843e47d4c5a1c5bd196a505837d3a10))
* add scene metadata SDK package ([c9e8459](https://github.com/honua-io/honua-sdk-dotnet/commit/c9e8459ca4e99be75fe78ed43802c8251226e4c2))
* add SDK geometry core ([3a39fdc](https://github.com/honua-io/honua-sdk-dotnet/commit/3a39fdc9c40d1a958bfd451612693d2fcfa920d6))
* add spec workspace SDK contracts ([075cffe](https://github.com/honua-io/honua-sdk-dotnet/commit/075cffe09a5995a4605fbf1d904b11a82013e09f))
* add STAC catalog client ([#150](https://github.com/honua-io/honua-sdk-dotnet/issues/150)) ([223b1ab](https://github.com/honua-io/honua-sdk-dotnet/commit/223b1abdf86ade23efbbf35d54d40deabc8e98d8))
* add styleId-keyed OGC styles client ([#184](https://github.com/honua-io/honua-sdk-dotnet/issues/184)) ([#187](https://github.com/honua-io/honua-sdk-dotnet/issues/187)) ([175ab77](https://github.com/honua-io/honua-sdk-dotnet/commit/175ab77c85cf90f0890a1f392f575ab970da39e1))
* add utility network trace contracts ([#121](https://github.com/honua-io/honua-sdk-dotnet/issues/121)) ([006c34c](https://github.com/honua-io/honua-sdk-dotnet/commit/006c34ce3017c30dfab7bbaeec6f316c6f6c7a53))
* complete admin contract gap coverage ([7cd992d](https://github.com/honua-io/honua-sdk-dotnet/commit/7cd992d83249e568adeaabb42a23c0bff4390f4a))
* complete admin contract gap coverage ([445362e](https://github.com/honua-io/honua-sdk-dotnet/commit/445362ec5db9db9d92a41264226c778fa05230f0))
* complete Phase 0 Epic [#402](https://github.com/honua-io/honua-sdk-dotnet/issues/402) - Mobile parity+innovation spec and contract freeze ([376b3ba](https://github.com/honua-io/honua-sdk-dotnet/commit/376b3ba9c2dc3c2c8453e6c441492526b5afd690))
* Console .NET client contracts for Blazor Web and MAUI hosts ([#166](https://github.com/honua-io/honua-sdk-dotnet/issues/166)) ([62fdcb6](https://github.com/honua-io/honua-sdk-dotnet/commit/62fdcb65e1403e6679a7b9250b4bb3b41a2b09db))
* Demo: admin bootstrap console and gRPC verification flow for .NET SDK ([#23](https://github.com/honua-io/honua-sdk-dotnet/issues/23)) ([19c6771](https://github.com/honua-io/honua-sdk-dotnet/commit/19c67713ba58dbefcaf5e836bc8260ce0dce32ea))
* **dotnet:** add featureserver and ogc features clients ([b6ade48](https://github.com/honua-io/honua-sdk-dotnet/commit/b6ade48cf3e4f9619a534006ad4bb04576d76ad1))
* enhanced gRPC capabilities for mobile SDK integration ([0bb1efa](https://github.com/honua-io/honua-sdk-dotnet/commit/0bb1efa062f4afa4b40e9200144caf26e28c5eb1)), closes [#359](https://github.com/honua-io/honua-sdk-dotnet/issues/359)
* expand geocoding parity ([1f7b449](https://github.com/honua-io/honua-sdk-dotnet/commit/1f7b449e00527f1f5b5a4fe1a64fff9e76df1948))
* expand geocoding parity ([0472d63](https://github.com/honua-io/honua-sdk-dotnet/commit/0472d63367fbba2439236dc4710a1cf317d8e077))
* expose grpc transport converter fixtures ([8397c7c](https://github.com/honua-io/honua-sdk-dotnet/commit/8397c7cf43a90e2362e8afcca79354a415e5bb3a))
* **geometry:** add GeographicBoundingBox WGS84 primitive ([#151](https://github.com/honua-io/honua-sdk-dotnet/issues/151)) ([cd0e066](https://github.com/honua-io/honua-sdk-dotnet/commit/cd0e066af630bf57cab761790d25dc803d0d8ede))
* graduate admin identity and license contracts ([c4dedb9](https://github.com/honua-io/honua-sdk-dotnet/commit/c4dedb97341f1067fd93de8b22d0274cc766c6b2))
* graduate admin identity and license contracts ([c6b4027](https://github.com/honua-io/honua-sdk-dotnet/commit/c6b4027b2722423094778decf697543eda3377f5))
* **grpc,abstractions:** migrate mobile-side transport mappings ([#154](https://github.com/honua-io/honua-sdk-dotnet/issues/154)) ([c94333f](https://github.com/honua-io/honua-sdk-dotnet/commit/c94333f9cd523110eb2f42953d7950613f9a2f69))
* **grpc,geoservices,ogcfeatures,offline:** expose RequestConverters publicly and surface Geometry transitively ([#155](https://github.com/honua-io/honua-sdk-dotnet/issues/155)) ([919077a](https://github.com/honua-io/honua-sdk-dotnet/commit/919077a86caef9bc5a7ee05e2c6b96589f6d835a))
* migrate mobile content from honua-server ([c45fc05](https://github.com/honua-io/honua-sdk-dotnet/commit/c45fc05e09a7ad2aaed8ff6fd5c5641e07f244c2))
* **offline:** add reusable sync core ([1b6fb56](https://github.com/honua-io/honua-sdk-dotnet/commit/1b6fb56f5292662d2c5a81269995d8a9616d0f95))
* **offline:** add reusable sync core ([b8cb509](https://github.com/honua-io/honua-sdk-dotnet/commit/b8cb5092cd0f987ae87f4927bb151dc11fafd29b))
* **offline:** migrate replica sync HTTP client from honua-mobile ([#153](https://github.com/honua-io/honua-sdk-dotnet/issues/153)) ([5c82ab8](https://github.com/honua-io/honua-sdk-dotnet/commit/5c82ab8d4b4258cae07cd591e62d208a9e2845f8))
* SDK publishing, geocoding client, and developer docs ([#7](https://github.com/honua-io/honua-sdk-dotnet/issues/7)) ([b4f6487](https://github.com/honua-io/honua-sdk-dotnet/commit/b4f64875af7472a6d5bbebcd90432043a1356f74))
* sdk(dotnet): add FeatureServer and OGC API Features read/query clients ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([390a50d](https://github.com/honua-io/honua-sdk-dotnet/commit/390a50d5295926c284713f7605c0d6dd657c5113))
* sdk(dotnet): add WFS read/query client ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([95a5cd2](https://github.com/honua-io/honua-sdk-dotnet/commit/95a5cd2ddeabb79d7d665fd8eada614b8832ff26))


### Bug Fixes

* address geometry review feedback ([3c4e250](https://github.com/honua-io/honua-sdk-dotnet/commit/3c4e250ad515b128b20190154f61747da250cb47))
* address repo review findings ([d8771ec](https://github.com/honua-io/honua-sdk-dotnet/commit/d8771ec15a1ac7fef78305f3e35e0208250cd480))
* address repo review findings ([c5288bf](https://github.com/honua-io/honua-sdk-dotnet/commit/c5288bffc718d20a4eb4016d74562829da6a5525))
* align .NET SDK publishing baseline ([9d14096](https://github.com/honua-io/honua-sdk-dotnet/commit/9d1409611aff6fa47bc56bc6222709d995504733))
* correct release please tag separator ([fb81b1e](https://github.com/honua-io/honua-sdk-dotnet/commit/fb81b1e8d78936c0a773bf3cd831e859f5dc7458))
* correct release please tag separator ([06f18ba](https://github.com/honua-io/honua-sdk-dotnet/commit/06f18bac8992cd80130bd296b3bf9e652b0d8930))
* **geoservices:** project GeoJSON Point geometry to FeatureServer {x,y} ([#156](https://github.com/honua-io/honua-sdk-dotnet/issues/156)) ([b9e2d1e](https://github.com/honua-io/honua-sdk-dotnet/commit/b9e2d1e6ae62880bb74731019e353c31404e3d7c))
* harden grpc transport and proto conversion ([1dae822](https://github.com/honua-io/honua-sdk-dotnet/commit/1dae822fbeb8b81a80e4fa6690ff0001213aa978))
* honor zero object id query limit ([c2f08b7](https://github.com/honua-io/honua-sdk-dotnet/commit/c2f08b7f7b39ef733f548f0e140b65634429cf28))
* remove Phase 0 docs from wrong repository ([baaf2e6](https://github.com/honua-io/honua-sdk-dotnet/commit/baaf2e658a23e98a683a20c737bfce224d885c37))


### Documentation

* add source-backed feature map ([555fda9](https://github.com/honua-io/honua-sdk-dotnet/commit/555fda9bbd5add0f6dc135b454516bf2105db107))
* fix incorrect server namespace in install docs ([0350a30](https://github.com/honua-io/honua-sdk-dotnet/commit/0350a305c0ccb07fbe5d1e174bf6381ae11e2222))
* update README with ApplyEdits, retry, streaming examples ([eb26619](https://github.com/honua-io/honua-sdk-dotnet/commit/eb26619e1937ae4368b37ff0e2610475b593a560))

## [Unreleased]

### Added

* `Honua.Sdk.Field`: native repeatable-section support. `FieldRecord.Repeats`
  carries captured rows (`FieldRepeatInstance`) per repeatable section, so repeat
  data is part of the portable record contract and round-trips through
  serialization, sync, and export rather than being flattened by consumers.
  `FormValidator` and `CalculatedFieldEvaluator` now evaluate each row against
  its own values; repeat-row validation errors are reported with field ids of
  the form `sectionId[index].fieldId`. Additive and backward compatible.

## [1.0.0] - 2026-05-21

First stable release of the Honua .NET SDK. Subsequent releases follow standard
SemVer; breaking changes will be gated behind a major bump.

### Public surface

* Twelve packages under one umbrella: install `Honua.Sdk` and call
  `AddHonua(o => o.BaseAddress = ...)` to register every enabled sub-package,
  or depend on the narrower `Honua.Sdk.*` packages directly for tighter
  transitive graphs.
* Every exception type derives from `Honua.Sdk.Abstractions.HonuaException`;
  misconfiguration is surfaced at registration time via
  `HonuaConfigurationException` rather than silently dialing
  `http://localhost`.
* `IHonuaAdminClient` is split into twelve role-segregated sub-interfaces
  (Services, Layers, Connections, Styles, Metadata, Compatibility, Manifest,
  Config, Identity, License, Observability, Deploy) for ISP-clean consumer
  surfaces. The aggregate interface remains as a convenience.
* `IHonuaStacClient` exposes a typed surface plus `IHonuaStacRawClient` with
  raw `JsonDocument` / `HttpResponseMessage` escape hatches for catalog
  extensions the typed surface does not yet model.

### Breaking changes

* REST and gRPC clients require an explicit `BaseAddress`; there is no
  baked-in `localhost` default.
* `HonuaClientOptions.MaxRetryAttempts` throws `ArgumentOutOfRangeException`
  when the value falls outside `[2, 5]`.
* Request DTOs (`QueryFeaturesRequest`, `ApplyEditsRequest`,
  `GetFeaturesRequest`, and roughly twenty Admin request types) are
  `sealed record` with `init`-only properties and `required` modifiers on
  identifying fields. Footgun defaults (`Where = "1=1"`, `OrderBy = ""`,
  `ResultRecordCount = 0`) are gone.
* `IHonuaGrpcClient` no longer extends `IDisposable` (the concrete
  `HonuaGrpcClient` still is). gRPC options expose only `BaseAddress` (`Uri`);
  the legacy `Address` string property has been removed.
* Cancellation parameters are uniformly named `cancellationToken` across
  every public API, matching the .NET Framework Design Guidelines.

### Packaging and build

* Central Package Management via `Directory.Packages.props`; the .NET SDK is
  pinned via `global.json` to `10.0.100` with `allowPrerelease: false`.
* Coverage gate at 30% line / 20% branch (measured coverage is 84% line /
  69% branch).
* NuGet signing required on release tags.
* CycloneDX SBOM emitted per package on release.
* CodeQL and dependency vulnerability audit run on every PR.

### Documentation

* Hosted DocFX API reference at
  <https://honua-io.github.io/honua-sdk-dotnet/>, deployed by
  `.github/workflows/docs.yml`.

## [0.1.17-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.16-alpha.1...dotnet-sdk-v0.1.17-alpha.1) (2026-05-20)


### Features

* **abstractions:** migrate provider-neutral request DTOs from honua-mobile ([#152](https://github.com/honua-io/honua-sdk-dotnet/issues/152)) ([890e1ee](https://github.com/honua-io/honua-sdk-dotnet/commit/890e1eefb5b152e7460ec7497f7a57d37d5e823e))
* add OGC API Records client ([#148](https://github.com/honua-io/honua-sdk-dotnet/issues/148)) ([59db134](https://github.com/honua-io/honua-sdk-dotnet/commit/59db1346cb793ceeac075a3e8dcb7767a7c0c88a))
* add STAC catalog client ([#150](https://github.com/honua-io/honua-sdk-dotnet/issues/150)) ([223b1ab](https://github.com/honua-io/honua-sdk-dotnet/commit/223b1abdf86ade23efbbf35d54d40deabc8e98d8))
* **geometry:** add GeographicBoundingBox WGS84 primitive ([#151](https://github.com/honua-io/honua-sdk-dotnet/issues/151)) ([cd0e066](https://github.com/honua-io/honua-sdk-dotnet/commit/cd0e066af630bf57cab761790d25dc803d0d8ede))
* **grpc,abstractions:** migrate mobile-side transport mappings ([#154](https://github.com/honua-io/honua-sdk-dotnet/issues/154)) ([c94333f](https://github.com/honua-io/honua-sdk-dotnet/commit/c94333f9cd523110eb2f42953d7950613f9a2f69))
* **grpc,geoservices,ogcfeatures,offline:** expose RequestConverters publicly and surface Geometry transitively ([#155](https://github.com/honua-io/honua-sdk-dotnet/issues/155)) ([919077a](https://github.com/honua-io/honua-sdk-dotnet/commit/919077a86caef9bc5a7ee05e2c6b96589f6d835a))
* **offline:** migrate replica sync HTTP client from honua-mobile ([#153](https://github.com/honua-io/honua-sdk-dotnet/issues/153)) ([5c82ab8](https://github.com/honua-io/honua-sdk-dotnet/commit/5c82ab8d4b4258cae07cd591e62d208a9e2845f8))

## [0.1.16-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.15-alpha.1...dotnet-sdk-v0.1.16-alpha.1) (2026-05-07)


### Features

* add .NET demo suite scaffold ([2e43860](https://github.com/honua-io/honua-sdk-dotnet/commit/2e4386077ccbffc3d2ed1ad92ebdf85a465a94a9))


### Documentation

* add source-backed feature map ([555fda9](https://github.com/honua-io/honua-sdk-dotnet/commit/555fda9bbd5add0f6dc135b454516bf2105db107))

## [0.1.15-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.14-alpha.1...dotnet-sdk-v0.1.15-alpha.1) (2026-04-30)


### Features

* add raster elevation enrichment contracts ([#125](https://github.com/honua-io/honua-sdk-dotnet/issues/125)) ([cf3a7e3](https://github.com/honua-io/honua-sdk-dotnet/commit/cf3a7e3ec843e47d4c5a1c5bd196a505837d3a10))

## [0.1.14-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.13-alpha.1...dotnet-sdk-v0.1.14-alpha.1) (2026-04-30)


### Features

* add advanced editing rule contracts ([#123](https://github.com/honua-io/honua-sdk-dotnet/issues/123)) ([c5c3256](https://github.com/honua-io/honua-sdk-dotnet/commit/c5c32567063d5a20fcc22ae1cdaf175796e8a135))

## [0.1.13-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.12-alpha.1...dotnet-sdk-v0.1.13-alpha.1) (2026-04-30)


### Features

* add utility network trace contracts ([#121](https://github.com/honua-io/honua-sdk-dotnet/issues/121)) ([006c34c](https://github.com/honua-io/honua-sdk-dotnet/commit/006c34ce3017c30dfab7bbaeec6f316c6f6c7a53))

## [0.1.12-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.11-alpha.1...dotnet-sdk-v0.1.12-alpha.1) (2026-04-30)


### Features

* add host-neutral geofence evaluation ([#118](https://github.com/honua-io/honua-sdk-dotnet/issues/118)) ([f5e95b8](https://github.com/honua-io/honua-sdk-dotnet/commit/f5e95b8f6eec73dc71b1d6c9f71a1e02ed560fbb))

## [0.1.11-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.10-alpha.1...dotnet-sdk-v0.1.11-alpha.1) (2026-04-30)


### Features

* add host-neutral plugin contracts ([#116](https://github.com/honua-io/honua-sdk-dotnet/issues/116)) ([2513c2c](https://github.com/honua-io/honua-sdk-dotnet/commit/2513c2ce9bd90f59fae6d3d56a8b7832b47dbab1))

## [0.1.10-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.9-alpha.1...dotnet-sdk-v0.1.10-alpha.1) (2026-04-30)


### Features

* add planar geometry analysis helpers ([#114](https://github.com/honua-io/honua-sdk-dotnet/issues/114)) ([134f954](https://github.com/honua-io/honua-sdk-dotnet/commit/134f954cae4837e716faf84e85319860571438ae))

## [0.1.9-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.8-alpha.1...dotnet-sdk-v0.1.9-alpha.1) (2026-04-30)


### Features

* add catalog discovery client ([#110](https://github.com/honua-io/honua-sdk-dotnet/issues/110)) ([b988c82](https://github.com/honua-io/honua-sdk-dotnet/commit/b988c8212a9ad04a0819c4454f4c932e5947c8ac))
* add feature stream contracts ([#111](https://github.com/honua-io/honua-sdk-dotnet/issues/111)) ([6b6e90a](https://github.com/honua-io/honua-sdk-dotnet/commit/6b6e90a692005f86d869d4c9b4c92a338fd48b2a))
* add OGC merge patch edit contracts ([#112](https://github.com/honua-io/honua-sdk-dotnet/issues/112)) ([0594ed3](https://github.com/honua-io/honua-sdk-dotnet/commit/0594ed32574a419c66cad53f2a8df88aaa8fd2ac))
* add production auth provider hooks ([f1f6a3a](https://github.com/honua-io/honua-sdk-dotnet/commit/f1f6a3a8f2a149911576df27a3ccc3806ebd187d))
* add production auth provider hooks ([64c3d0f](https://github.com/honua-io/honua-sdk-dotnet/commit/64c3d0f2e857934f202de79596c6aa319931a116))
* expand geocoding parity ([1f7b449](https://github.com/honua-io/honua-sdk-dotnet/commit/1f7b449e00527f1f5b5a4fe1a64fff9e76df1948))
* expand geocoding parity ([0472d63](https://github.com/honua-io/honua-sdk-dotnet/commit/0472d63367fbba2439236dc4710a1cf317d8e077))

## [0.1.8-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.7-alpha.1...dotnet-sdk-v0.1.8-alpha.1) (2026-04-30)


### Features

* add field workflow SDK package ([#103](https://github.com/honua-io/honua-sdk-dotnet/issues/103)) ([83f2f35](https://github.com/honua-io/honua-sdk-dotnet/commit/83f2f35e990fc0d54ba71af6c70a6c49779b42dd))

## [0.1.7-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.6-alpha.1...dotnet-sdk-v0.1.7-alpha.1) (2026-04-30)


### Features

* add scene metadata SDK package ([c9e8459](https://github.com/honua-io/honua-sdk-dotnet/commit/c9e8459ca4e99be75fe78ed43802c8251226e4c2))

## [0.1.6-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.5-alpha.1...dotnet-sdk-v0.1.6-alpha.1) (2026-04-30)


### Features

* .NET SDK sample app and staging integration test suite (#honua-sdk-dotnet-3) ([1d519b0](https://github.com/honua-io/honua-sdk-dotnet/commit/1d519b0b928bfb5626cc1c9af466d9a07abeaad8))
* add .NET compatibility baseline ([#14](https://github.com/honua-io/honua-sdk-dotnet/issues/14)) ([#17](https://github.com/honua-io/honua-sdk-dotnet/issues/17)) ([b71c696](https://github.com/honua-io/honua-sdk-dotnet/commit/b71c696d483c8b322cd46ecf1acf67a4429f7cdf))
* add feature rest parity knobs ([5d2c54c](https://github.com/honua-io/honua-sdk-dotnet/commit/5d2c54c57047caf723bfbc9b50a923471b27ba1d))
* add feature REST parity knobs ([e2e82da](https://github.com/honua-io/honua-sdk-dotnet/commit/e2e82da0afc0152b9a9c3c811eaea33adfeac16a))
* add HTTP retry with resilience handler for Admin and Geocoding clients ([546f221](https://github.com/honua-io/honua-sdk-dotnet/commit/546f22110050cb06fb659cea765e9cc4a5bd3df1))
* add observability and deploy control endpoints to admin client ([6dd0cdf](https://github.com/honua-io/honua-sdk-dotnet/commit/6dd0cdf4785f68e8445b2636452ce876aa1f5a42))
* add observability and deploy control endpoints to admin client ([02c4e04](https://github.com/honua-io/honua-sdk-dotnet/commit/02c4e04782fafa46a7fe0fd0e9c5153495c296be))
* add SDK geometry core ([3a39fdc](https://github.com/honua-io/honua-sdk-dotnet/commit/3a39fdc9c40d1a958bfd451612693d2fcfa920d6))
* add spec workspace SDK contracts ([075cffe](https://github.com/honua-io/honua-sdk-dotnet/commit/075cffe09a5995a4605fbf1d904b11a82013e09f))
* complete admin contract gap coverage ([7cd992d](https://github.com/honua-io/honua-sdk-dotnet/commit/7cd992d83249e568adeaabb42a23c0bff4390f4a))
* complete admin contract gap coverage ([445362e](https://github.com/honua-io/honua-sdk-dotnet/commit/445362ec5db9db9d92a41264226c778fa05230f0))
* complete Phase 0 Epic [#402](https://github.com/honua-io/honua-sdk-dotnet/issues/402) - Mobile parity+innovation spec and contract freeze ([376b3ba](https://github.com/honua-io/honua-sdk-dotnet/commit/376b3ba9c2dc3c2c8453e6c441492526b5afd690))
* Demo: admin bootstrap console and gRPC verification flow for .NET SDK ([#23](https://github.com/honua-io/honua-sdk-dotnet/issues/23)) ([19c6771](https://github.com/honua-io/honua-sdk-dotnet/commit/19c67713ba58dbefcaf5e836bc8260ce0dce32ea))
* **dotnet:** add featureserver and ogc features clients ([b6ade48](https://github.com/honua-io/honua-sdk-dotnet/commit/b6ade48cf3e4f9619a534006ad4bb04576d76ad1))
* enhanced gRPC capabilities for mobile SDK integration ([0bb1efa](https://github.com/honua-io/honua-sdk-dotnet/commit/0bb1efa062f4afa4b40e9200144caf26e28c5eb1)), closes [#359](https://github.com/honua-io/honua-sdk-dotnet/issues/359)
* expose grpc transport converter fixtures ([8397c7c](https://github.com/honua-io/honua-sdk-dotnet/commit/8397c7cf43a90e2362e8afcca79354a415e5bb3a))
* graduate admin identity and license contracts ([c4dedb9](https://github.com/honua-io/honua-sdk-dotnet/commit/c4dedb97341f1067fd93de8b22d0274cc766c6b2))
* graduate admin identity and license contracts ([c6b4027](https://github.com/honua-io/honua-sdk-dotnet/commit/c6b4027b2722423094778decf697543eda3377f5))
* migrate mobile content from honua-server ([c45fc05](https://github.com/honua-io/honua-sdk-dotnet/commit/c45fc05e09a7ad2aaed8ff6fd5c5641e07f244c2))
* **offline:** add reusable sync core ([1b6fb56](https://github.com/honua-io/honua-sdk-dotnet/commit/1b6fb56f5292662d2c5a81269995d8a9616d0f95))
* **offline:** add reusable sync core ([b8cb509](https://github.com/honua-io/honua-sdk-dotnet/commit/b8cb5092cd0f987ae87f4927bb151dc11fafd29b))
* SDK publishing, geocoding client, and developer docs ([#7](https://github.com/honua-io/honua-sdk-dotnet/issues/7)) ([b4f6487](https://github.com/honua-io/honua-sdk-dotnet/commit/b4f64875af7472a6d5bbebcd90432043a1356f74))
* sdk(dotnet): add FeatureServer and OGC API Features read/query clients ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([390a50d](https://github.com/honua-io/honua-sdk-dotnet/commit/390a50d5295926c284713f7605c0d6dd657c5113))
* sdk(dotnet): add WFS read/query client ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([95a5cd2](https://github.com/honua-io/honua-sdk-dotnet/commit/95a5cd2ddeabb79d7d665fd8eada614b8832ff26))


### Bug Fixes

* address geometry review feedback ([3c4e250](https://github.com/honua-io/honua-sdk-dotnet/commit/3c4e250ad515b128b20190154f61747da250cb47))
* address repo review findings ([d8771ec](https://github.com/honua-io/honua-sdk-dotnet/commit/d8771ec15a1ac7fef78305f3e35e0208250cd480))
* address repo review findings ([c5288bf](https://github.com/honua-io/honua-sdk-dotnet/commit/c5288bffc718d20a4eb4016d74562829da6a5525))
* align .NET SDK publishing baseline ([9d14096](https://github.com/honua-io/honua-sdk-dotnet/commit/9d1409611aff6fa47bc56bc6222709d995504733))
* correct release please tag separator ([fb81b1e](https://github.com/honua-io/honua-sdk-dotnet/commit/fb81b1e8d78936c0a773bf3cd831e859f5dc7458))
* correct release please tag separator ([06f18ba](https://github.com/honua-io/honua-sdk-dotnet/commit/06f18bac8992cd80130bd296b3bf9e652b0d8930))
* harden grpc transport and proto conversion ([1dae822](https://github.com/honua-io/honua-sdk-dotnet/commit/1dae822fbeb8b81a80e4fa6690ff0001213aa978))
* honor zero object id query limit ([c2f08b7](https://github.com/honua-io/honua-sdk-dotnet/commit/c2f08b7f7b39ef733f548f0e140b65634429cf28))
* remove Phase 0 docs from wrong repository ([baaf2e6](https://github.com/honua-io/honua-sdk-dotnet/commit/baaf2e658a23e98a683a20c737bfce224d885c37))


### Documentation

* fix incorrect server namespace in install docs ([0350a30](https://github.com/honua-io/honua-sdk-dotnet/commit/0350a305c0ccb07fbe5d1e174bf6381ae11e2222))
* update README with ApplyEdits, retry, streaming examples ([eb26619](https://github.com/honua-io/honua-sdk-dotnet/commit/eb26619e1937ae4368b37ff0e2610475b593a560))

## [0.1.5-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.4-alpha.1...dotnet-sdk-v0.1.5-alpha.1) (2026-04-30)


### Features

* add routing client contracts ([5fc9ffd](https://github.com/honua-io/honua-sdk-dotnet/commit/5fc9ffd3432016819fd54c1493fe52e184057816))

## [0.1.4-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.3-alpha.1...dotnet-sdk-v0.1.4-alpha.1) (2026-04-30)


### Features

* add SDK geometry core ([3a39fdc](https://github.com/honua-io/honua-sdk-dotnet/commit/3a39fdc9c40d1a958bfd451612693d2fcfa920d6))


### Bug Fixes

* address geometry review feedback ([3c4e250](https://github.com/honua-io/honua-sdk-dotnet/commit/3c4e250ad515b128b20190154f61747da250cb47))

## [0.1.3-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.2-alpha.1...dotnet-sdk-v0.1.3-alpha.1) (2026-04-30)


### Features

* add feature rest parity knobs ([5d2c54c](https://github.com/honua-io/honua-sdk-dotnet/commit/5d2c54c57047caf723bfbc9b50a923471b27ba1d))
* add feature REST parity knobs ([e2e82da](https://github.com/honua-io/honua-sdk-dotnet/commit/e2e82da0afc0152b9a9c3c811eaea33adfeac16a))

## [0.1.2-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.1-alpha.1...dotnet-sdk-v0.1.2-alpha.1) (2026-04-29)


### Features

* complete admin contract gap coverage ([7cd992d](https://github.com/honua-io/honua-sdk-dotnet/commit/7cd992d83249e568adeaabb42a23c0bff4390f4a))
* complete admin contract gap coverage ([445362e](https://github.com/honua-io/honua-sdk-dotnet/commit/445362ec5db9db9d92a41264226c778fa05230f0))

## [0.1.1-alpha.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v0.1.0-alpha.1...dotnet-sdk-v0.1.1-alpha.1) (2026-04-29)


### Features

* .NET SDK sample app and staging integration test suite (#honua-sdk-dotnet-3) ([1d519b0](https://github.com/honua-io/honua-sdk-dotnet/commit/1d519b0b928bfb5626cc1c9af466d9a07abeaad8))
* add .NET compatibility baseline ([#14](https://github.com/honua-io/honua-sdk-dotnet/issues/14)) ([#17](https://github.com/honua-io/honua-sdk-dotnet/issues/17)) ([b71c696](https://github.com/honua-io/honua-sdk-dotnet/commit/b71c696d483c8b322cd46ecf1acf67a4429f7cdf))
* add HTTP retry with resilience handler for Admin and Geocoding clients ([546f221](https://github.com/honua-io/honua-sdk-dotnet/commit/546f22110050cb06fb659cea765e9cc4a5bd3df1))
* add observability and deploy control endpoints to admin client ([6dd0cdf](https://github.com/honua-io/honua-sdk-dotnet/commit/6dd0cdf4785f68e8445b2636452ce876aa1f5a42))
* add observability and deploy control endpoints to admin client ([02c4e04](https://github.com/honua-io/honua-sdk-dotnet/commit/02c4e04782fafa46a7fe0fd0e9c5153495c296be))
* add spec workspace SDK contracts ([075cffe](https://github.com/honua-io/honua-sdk-dotnet/commit/075cffe09a5995a4605fbf1d904b11a82013e09f))
* complete Phase 0 Epic [#402](https://github.com/honua-io/honua-sdk-dotnet/issues/402) - Mobile parity+innovation spec and contract freeze ([376b3ba](https://github.com/honua-io/honua-sdk-dotnet/commit/376b3ba9c2dc3c2c8453e6c441492526b5afd690))
* Demo: admin bootstrap console and gRPC verification flow for .NET SDK ([#23](https://github.com/honua-io/honua-sdk-dotnet/issues/23)) ([19c6771](https://github.com/honua-io/honua-sdk-dotnet/commit/19c67713ba58dbefcaf5e836bc8260ce0dce32ea))
* **dotnet:** add featureserver and ogc features clients ([b6ade48](https://github.com/honua-io/honua-sdk-dotnet/commit/b6ade48cf3e4f9619a534006ad4bb04576d76ad1))
* enhanced gRPC capabilities for mobile SDK integration ([0bb1efa](https://github.com/honua-io/honua-sdk-dotnet/commit/0bb1efa062f4afa4b40e9200144caf26e28c5eb1)), closes [#359](https://github.com/honua-io/honua-sdk-dotnet/issues/359)
* expose grpc transport converter fixtures ([8397c7c](https://github.com/honua-io/honua-sdk-dotnet/commit/8397c7cf43a90e2362e8afcca79354a415e5bb3a))
* graduate admin identity and license contracts ([c4dedb9](https://github.com/honua-io/honua-sdk-dotnet/commit/c4dedb97341f1067fd93de8b22d0274cc766c6b2))
* graduate admin identity and license contracts ([c6b4027](https://github.com/honua-io/honua-sdk-dotnet/commit/c6b4027b2722423094778decf697543eda3377f5))
* migrate mobile content from honua-server ([c45fc05](https://github.com/honua-io/honua-sdk-dotnet/commit/c45fc05e09a7ad2aaed8ff6fd5c5641e07f244c2))
* **offline:** add reusable sync core ([1b6fb56](https://github.com/honua-io/honua-sdk-dotnet/commit/1b6fb56f5292662d2c5a81269995d8a9616d0f95))
* **offline:** add reusable sync core ([b8cb509](https://github.com/honua-io/honua-sdk-dotnet/commit/b8cb5092cd0f987ae87f4927bb151dc11fafd29b))
* SDK publishing, geocoding client, and developer docs ([#7](https://github.com/honua-io/honua-sdk-dotnet/issues/7)) ([b4f6487](https://github.com/honua-io/honua-sdk-dotnet/commit/b4f64875af7472a6d5bbebcd90432043a1356f74))
* sdk(dotnet): add FeatureServer and OGC API Features read/query clients ([#473](https://github.com/honua-io/honua-sdk-dotnet/issues/473)) ([390a50d](https://github.com/honua-io/honua-sdk-dotnet/commit/390a50d5295926c284713f7605c0d6dd657c5113))
* sdk(dotnet): add WFS read/query client ([#474](https://github.com/honua-io/honua-sdk-dotnet/issues/474)) ([95a5cd2](https://github.com/honua-io/honua-sdk-dotnet/commit/95a5cd2ddeabb79d7d665fd8eada614b8832ff26))


### Bug Fixes

* address repo review findings ([d8771ec](https://github.com/honua-io/honua-sdk-dotnet/commit/d8771ec15a1ac7fef78305f3e35e0208250cd480))
* address repo review findings ([c5288bf](https://github.com/honua-io/honua-sdk-dotnet/commit/c5288bffc718d20a4eb4016d74562829da6a5525))
* align .NET SDK publishing baseline ([9d14096](https://github.com/honua-io/honua-sdk-dotnet/commit/9d1409611aff6fa47bc56bc6222709d995504733))
* correct release please tag separator ([fb81b1e](https://github.com/honua-io/honua-sdk-dotnet/commit/fb81b1e8d78936c0a773bf3cd831e859f5dc7458))
* correct release please tag separator ([06f18ba](https://github.com/honua-io/honua-sdk-dotnet/commit/06f18bac8992cd80130bd296b3bf9e652b0d8930))
* harden grpc transport and proto conversion ([1dae822](https://github.com/honua-io/honua-sdk-dotnet/commit/1dae822fbeb8b81a80e4fa6690ff0001213aa978))
* honor zero object id query limit ([c2f08b7](https://github.com/honua-io/honua-sdk-dotnet/commit/c2f08b7f7b39ef733f548f0e140b65634429cf28))
* remove Phase 0 docs from wrong repository ([baaf2e6](https://github.com/honua-io/honua-sdk-dotnet/commit/baaf2e658a23e98a683a20c737bfce224d885c37))


### Documentation

* fix incorrect server namespace in install docs ([0350a30](https://github.com/honua-io/honua-sdk-dotnet/commit/0350a305c0ccb07fbe5d1e174bf6381ae11e2222))
* update README with ApplyEdits, retry, streaming examples ([eb26619](https://github.com/honua-io/honua-sdk-dotnet/commit/eb26619e1937ae4368b37ff0e2610475b593a560))

## [0.1.0-alpha.1] - Unreleased

### Added

- Admin client SDK (`Honua.Sdk.Admin`) for managing services, layers, and configuration
- gRPC client SDK (`Honua.Sdk.Grpc`) for FeatureService queries and edits
- WFS 2.0 read/query client SDK (`Honua.Sdk.Wfs`) for GetCapabilities, GetFeature, DescribeFeatureType
- DI registration extensions (`AddHonuaGrpc`, `AddHonuaAdmin`, `AddHonuaGeocoding`, `AddHonuaWfs`)
- Typed request/response models for feature queries
- Automatic retry with exponential backoff and jitter for gRPC and WFS clients

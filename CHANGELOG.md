# Changelog

All notable changes to the Honua .NET SDK will be documented in this file.

## [8.0.0-preview.1](https://github.com/honua-io/honua-sdk-dotnet/compare/dotnet-sdk-v7.0.0...dotnet-sdk-v8.0.0-preview.1) (2026-12-29)


### ⚠ BREAKING CHANGES

* **admin:** BuildCatalogLayer throws HonuaAdminOperationException instead of falling back to the storage layer id when ServiceLayerIndex is absent.
* **admin:** OpsDatabaseHealth.ErrorRate and OpsHealthHistoryVitalsPoint.ErrorRate are now double? so callers can distinguish an unmeasured rate (null) from 0.
* the FeatureServer add, update and delete helpers take FeatureServerEditOptions instead of rollbackOnFailure.
* a replica reply whose changes or generation cannot be read raises ReplicaSyncException.
* SourceDescriptor.Capabilities is null when a source declares none, and an empty list now allows nothing. An id with a comma throws ArgumentException where the protocol cannot carry it. An OData key that a caller has already escaped is escaped again. The FeatureServer add, update and delete helpers take gdbVersion before the cancellation token.
* **offline:** an edit that the server keeps forbidding now fails at the attempt limit instead of waiting without end, a keyed update or delete that always gets a conflict for the whole request waits instead of failing, and failure reasons no longer hold the exception type or stack trace.
* image service statistics refuse CellSize, because the server's operation has no parameter for it. Zarr v3 arrays without a codec list, dictionary indices outside their dictionary and short Parquet pages are refused.
* HonuaAgentSafetyPolicy.ConfirmationToken is removed; use ConfirmationHandler, which is asked for every call. Handlers from PrimaryHttpMessageHandlerFactory must set AllowAutoRedirect to false. Tile origins other than the configured one must be listed in AllowedTileOrigins. The portal service throws HonuaConfigurationException for a handler that follows redirects. Signing refuses identifiers with control characters.
* a DateTimeOffset attribute is sent as a timestamp with offset. The inputs and answers above throw.
* these inputs were accepted, dropped or misread before.
* a missing answer, null and empty text are equal in expressions and visibility rules.
* an edit whose Session names no version throws, and so does every gRPC, OGC API Features and WFS edit with a Session.
* **field:** Answers of multiple choice questions are imported as string arrays, and Skipped lists every column that is not in the form.
* search extents past 180 degrees, type nested GML text, refuse pages sent as vector tiles (#913, #900)
* an offline update of a feature that the server deleted is a conflict instead of a failed edit.
* IHonuaODataClient.GetDeltaByLinkAsync takes the query of the first page before the cancellation token, and checks the output CRS with it.
* raise messages sent instead of images, and small client defects (#900, #913)
* report extents, grids, short files and errors of the readers as they are (#913, #809)
* these calls now throw where they returned an empty or partial result, or ignored an option.
* FeatureStreamEvent.SequenceNumber and SequenceToken hold the place in the stored changes. The event ID moved to the new EventId. Snapshot rows and reset events have neither value.
* **admin:** HonuaStacItem.Properties holds JsonElement values.
* **ai:** The maximum record count in the layer description can be absent.
* **admin:** BatchGeocodeAsync returns one entry for each address, null where no place matched. CatalogLayer.SourceDescriptor is null for a layer whose service has no FeatureServer. Admin calls that the server answers without data throw instead of returning an empty list.
* **admin:** CountryCodes takes two-letter ISO 3166-1 codes, such as US.
* IOfflineChangeJournal has the new members GetFailedAsync, RetryFailedAsync, DiscardAsync and StoreDeliveryAsync, and MarkFailedAsync must keep the edit. OfflineSyncRunResult.Succeeded is false while the journal keeps a failed edit. HTTP 403 and 407 hold an edit for retry instead of failing it.
* catalog groups, saved sources, tags, owner, namespace and date sort, FormPackageClient.DownloadAsync and ParseFormDefinition, FormPackageException.ErrorCode, and the limit of GetRecentErrorsAsync are removed: the server has no route or parameter for them.
* **console-share:** ValidateDependencyClosureAsync, RevokeEmbedTokenAsync, HonuaShareVisibility, HonuaShareGrant, HonuaShareItem, HonuaShareItemDetail and HonuaShareDependency are removed: the server has no grant list and cannot revoke an embed token. Public links are revoked by item and token id.
* **field:** a bare name in a CSV mapping selects the form field when the form declares it. Set ExportColumn.IsRecordColumn to select the record's own column.
* a geometry element or type that cannot be read throws NotSupportedException. It was read as no geometry.
* a filter, percentiles, a resampling method, or a statistic that the operation does not return throws NotSupportedException. So does a request with both an extent and an area of interest.
* GetDescriptorAsync no longer lists edits, attachments or related records that the server does not declare, so HonuaSource refuses such an edit before it is sent.
* a geofence and a position are compared only when the CRS of both is known, by an SRID or by SourceSpatialReference. An analysis of two geometries refuses one with an SRID and one without.
* HonuaBufferOptions.Distance is nullable and must be set. Options that the server refuses now throw before a request is sent.
* ReadChunkAsync throws for a chunk it cannot decode instead of returning the stored bytes. Set ZarrChunkRequest.Decompress to false to get them.
* refuse metre buffers in degrees in the geofence monitor and state the distance unit ([#878](https://github.com/honua-io/honua-sdk-dotnet/issues/878))
* keep the order and local value of an update named by its OBJECTID attribute ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877))
* every paged read ends, and MaxPages always marks the last page
* report a sign-in that gets no answer as a sign-in failure that wrote nothing ([#866](https://github.com/honua-io/honua-sdk-dotnet/issues/866))
* read OGC API Features rows in a system that puts northing first ([#827](https://github.com/honua-io/honua-sdk-dotnet/issues/827))
* do not follow a redirect of a native gRPC call ([#861](https://github.com/honua-io/honua-sdk-dotnet/issues/861))
* name an incomplete page read by the protocol that was read ([#806](https://github.com/honua-io/honua-sdk-dotnet/issues/806))
* an empty Ids or ExternalIds list returns an empty page from the typed Records and STAC methods and throws ArgumentException from the JSON and raw methods. A layer selection with an empty ObjectIds list runs on no rows, and a spatial join refuses such a list on its join layer.
* Records, STAC and Portal page methods have no 100-page limit, and every listed read throws when a server repeats a page or ends before the total it reported. The MCP tool list throws when a page is empty but names another page.
* **geometry:** a GML geometry whose parts name different vertical coordinate systems throws FormatException.
* class gRPC Internal and Unknown like an HTTP 500, and keep the reason a scene session is refused ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823))
* **geometry:** GeoParquet timestamp properties are ISO 8601 text instead of raw counts.
* **geometry:** a GML geometry whose parts name different coordinate systems or axis orders throws FormatException.
* **ogc-features:** an OGC API Features update replaces a JSON object value instead of merging it, and refuses a null inside that object.
* **geoservices:** RequestConverters refuses GeoJSON that GeoServices JSON cannot express instead of passing it on.
* **offline:** OGC API Features, WFS and GeoServices REST paging throws HonuaHttpException instead of InvalidOperationException when the pages of a result contradict each other.
* a client built on an application's own HttpClient throws HonuaHttpException, not HttpRequestException, when the server cannot be reached.
* refuse an unusable saved form submission with the field that is wrong ([#845](https://github.com/honua-io/honua-sdk-dotnet/issues/845))
* **geometry:** a URN or URI of a northing-first projected CRS now means northing before easting, and shared queries refuse such a CRS.
* HonuaConfirmationRequest.Arguments keeps the name of a sensitive argument, at every depth, and shows [REDACTED] as its value. It used to leave the argument out.
* a base address that already ends with the service path, such as https://server/odata, now has that path twice; use the server address.
* an empty id list no longer reads every row.
* HonuaODataClientOptions.MaxAutoPages is nullable and has no default, DefaultMaxAutoPages is removed, and QueryPagesAsync throws when a next link repeats.

### refactor

* pass edit helper options as one object ([#948](https://github.com/honua-io/honua-sdk-dotnet/issues/948)) ([d138f39](https://github.com/honua-io/honua-sdk-dotnet/commit/d138f393a06f12fb749d9c8b7589a5078cc47562))


### Features

* **abstractions:** add FeatureEditFeature.FromAttributes and QueryFeaturesAsync streaming (NET-130) ([72d4b2c](https://github.com/honua-io/honua-sdk-dotnet/commit/72d4b2caf92d366e6a5d14997572fbbefd0bd6b6))
* **abstractions:** add FeatureEditFeature.FromAttributes and QueryFeaturesAsync streaming (NET-130) ([e0e2ff1](https://github.com/honua-io/honua-sdk-dotnet/commit/e0e2ff137cade9da46f1722bb52c46336a733046))
* add AOT-safe elevation and data enrichment clients (NET-137) ([5de62ab](https://github.com/honua-io/honua-sdk-dotnet/commit/5de62abbc028167fcfcf9d777165159e48e9b583))
* add AOT-safe elevation and data enrichment clients (NET-137) ([d24575b](https://github.com/honua-io/honua-sdk-dotnet/commit/d24575b5ec904346915a8f7ccd5132906a19cfc2))
* **ai:** add tool-parity suite, arg typo suggestions, and empty-page nextOffset guard ([bd37373](https://github.com/honua-io/honua-sdk-dotnet/commit/bd3737347d4333f16d17a8f37826f28459788070))
* **ai:** add tool-parity suite, arg typo suggestions, and empty-page nextOffset guard ([61caaa7](https://github.com/honua-io/honua-sdk-dotnet/commit/61caaa74f1b013f7cda8ddf351d11f4230382eb8))
* bound every download and event stream, with options to raise the limits ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([fecd882](https://github.com/honua-io/honua-sdk-dotnet/commit/fecd8828004aaa0df636d38d1e3242f79bd6d644))
* **cli:** add layers, describe, query, and export commands (NET-141) ([db0d0e2](https://github.com/honua-io/honua-sdk-dotnet/commit/db0d0e22daa924c02e4059fb6071f298fdac3005))
* **coverages:** implement IHonuaElevationDataClient and record raster.terrain-rgb and serve.elevation coverage ([#974](https://github.com/honua-io/honua-sdk-dotnet/issues/974)) ([e23bffc](https://github.com/honua-io/honua-sdk-dotnet/commit/e23bffc51d93bc6864f7a7eda6dcaad1e1274cd7))
* **formats:** decode Snappy GeoParquet and LZW/ZSTD COG tiles (NET-086) ([4be18cc](https://github.com/honua-io/honua-sdk-dotnet/commit/4be18cce2146d1a1179542c5ca9b412cb2ad591e))
* **geometry:** add common GRS80 geographic and southern UTM EPSG codes (NET-085) ([a614df0](https://github.com/honua-io/honua-sdk-dotnet/commit/a614df07002a815102bef639e373db1ae0a74d59))
* **geometry:** add local WGS84 geodesic calculator (NET-136) ([3382be6](https://github.com/honua-io/honua-sdk-dotnet/commit/3382be61ed302b0dce238a17be3d26de28923032))
* **geometry:** query remote GeoParquet files in place via HTTP Range (NET-140) ([cde181e](https://github.com/honua-io/honua-sdk-dotnet/commit/cde181eaec9ca230fa040ddf747627c249dffc9f))
* **geometry:** query remote GeoParquet files in place via HTTP Range (NET-140) ([39d3beb](https://github.com/honua-io/honua-sdk-dotnet/commit/39d3bebe88695b8cf53d846db7712d7aee94ba0e))
* **geometry:** read GeoParquet files with zstd pages ([#937](https://github.com/honua-io/honua-sdk-dotnet/issues/937)) ([3a3fc67](https://github.com/honua-io/honua-sdk-dotnet/commit/3a3fc67474884eae9a7f3cda46a127a480a33651))
* **geoservices:** list services and layers without an admin key (NET-089) ([b44117a](https://github.com/honua-io/honua-sdk-dotnet/commit/b44117aa5c728cac55f72e558ae59b2b798f6617))
* let callers change the size limit of a page of features ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([29bdab9](https://github.com/honua-io/honua-sdk-dotnet/commit/29bdab90a6b0ad8a12ce236fa924cdccc3b0137d))
* let callers change the size limit of a registered FeatureServer client ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([a1062da](https://github.com/honua-io/honua-sdk-dotnet/commit/a1062da2d973ee8911745241d014e04fabd58a73))
* local WGS84 geodesic calculator and CLI data commands (NET-136, NET-141) ([8382354](https://github.com/honua-io/honua-sdk-dotnet/commit/838235499eceef011d4059613bb76b178caa1412))
* **offline:** accept updated applyEdits error codes 1011/3002/3003/3005 ([#957](https://github.com/honua-io/honua-sdk-dotnet/issues/957)) ([77ddcce](https://github.com/honua-io/honua-sdk-dotnet/commit/77ddcce8b82d6691ab734d4113520b96f53b0001))
* **offline:** add crash-safe AOT-compatible JSON-file offline sync store (NET-131) ([ecaab0e](https://github.com/honua-io/honua-sdk-dotnet/commit/ecaab0e71469b79ae35806b0b2651825fe29db24))
* **offline:** add crash-safe AOT-compatible JSON-file offline sync store (NET-131) ([9e15686](https://github.com/honua-io/honua-sdk-dotnet/commit/9e156862830d4efc3ae10667c99c81aa9bcc3fd1))
* **offline:** find server changes before a queued edit overwrites them ([#833](https://github.com/honua-io/honua-sdk-dotnet/issues/833)) ([e2680c5](https://github.com/honua-io/honua-sdk-dotnet/commit/e2680c5e70b3bfc9fa8d6ae2ed2e221680c3ebed))
* **offline:** incremental replica delta pull and updated applyEdits error codes ([4702c32](https://github.com/honua-io/honua-sdk-dotnet/commit/4702c32f9b91a37d9be54f5c7b81dab21c904d75))
* **offline:** pull incremental replica deltas when checkpoint has replica cursor ([#811](https://github.com/honua-io/honua-sdk-dotnet/issues/811), NET-132) ([284ddb6](https://github.com/honua-io/honua-sdk-dotnet/commit/284ddb68d3ab0b2706bb56f9f21ec3b542a953da))
* **offline:** take the clock from the options, and run the shared scenarios on stored files ([#758](https://github.com/honua-io/honua-sdk-dotnet/issues/758)) ([3f2ee1e](https://github.com/honua-io/honua-sdk-dotnet/commit/3f2ee1e88e06f5e7bfdfa76315b1f182a133107f))
* **ogc:** add OGC API EDR and SensorThings v1.1 clients (Refs [#647](https://github.com/honua-io/honua-sdk-dotnet/issues/647)) ([c43fc2a](https://github.com/honua-io/honua-sdk-dotnet/commit/c43fc2ae90125df8391de38973dbc63bb0e9a009))
* **ogc:** add OGC API EDR and SensorThings v1.1 read clients ([8f6354b](https://github.com/honua-io/honua-sdk-dotnet/commit/8f6354b46699b0bb028eeaacd5ebe7ff41c2992e))
* **ogc:** add STA v1.1 paging, ingestion, and DI for EDR/STA ([1ac9bb1](https://github.com/honua-io/honua-sdk-dotnet/commit/1ac9bb1781c8b01dd9776c015a21f80494e50b28))
* **ogc:** add STA v1.1 paging, ingestion, and DI for EDR/STA (Closes [#647](https://github.com/honua-io/honua-sdk-dotnet/issues/647)) ([01fd119](https://github.com/honua-io/honua-sdk-dotnet/commit/01fd1192eb52d4708a6eb86ce43e5f495b4a0009))
* **processes:** add 10 typed GP helpers for proximity, interpolation, and conversion ([cc49248](https://github.com/honua-io/honua-sdk-dotnet/commit/cc49248fb9708a958830331a40a456851af08d81))
* **processes:** add 10 typed GP helpers for proximity, interpolation, and conversion (Refs [#954](https://github.com/honua-io/honua-sdk-dotnet/issues/954)) ([f70bf71](https://github.com/honua-io/honua-sdk-dotnet/commit/f70bf71cb241a0f0b27a5bb8017fdbba9f99ff2d))
* **processes:** add 11 typed GP helpers matching server catalog ([d197f80](https://github.com/honua-io/honua-sdk-dotnet/commit/d197f80d33894e236866fa00e3193c8156f5587d))
* **processes:** add 11 typed GP helpers matching server catalog (Refs [#954](https://github.com/honua-io/honua-sdk-dotnet/issues/954)) ([dd84d2b](https://github.com/honua-io/honua-sdk-dotnet/commit/dd84d2b9f0712f4e3097a56db12b4022460ee53e))
* **processes:** add typed aspect, hillshade, statistics, histogram, mosaic, and resample helpers ([b60c67c](https://github.com/honua-io/honua-sdk-dotnet/commit/b60c67cec952268b014d6be4f004efd6a60c8c10))
* **processes:** add typed aspect, hillshade, statistics, histogram, mosaic, and resample helpers ([#954](https://github.com/honua-io/honua-sdk-dotnet/issues/954)) ([bbe555e](https://github.com/honua-io/honua-sdk-dotnet/commit/bbe555ec190a1979e0a1bfc1db5ea210f833eeec))
* **processes:** add typed GP helpers for catalog cluster/density, enrich, and vector conversion ([ea55904](https://github.com/honua-io/honua-sdk-dotnet/commit/ea55904e505896ced3ae20d4d55093121dedc62e))
* **processes:** add typed GP helpers for catalog cluster/density, enrich, and vector conversion ([f6f4674](https://github.com/honua-io/honua-sdk-dotnet/commit/f6f467473cbb12ce76c1e6fd8da5787a470c24c6))
* read OGC API Features rows in a system that puts northing first ([#827](https://github.com/honua-io/honua-sdk-dotnet/issues/827)) ([e7187f9](https://github.com/honua-io/honua-sdk-dotnet/commit/e7187f93f22f664e2430d4f25460d69f95467ea1))
* select and order the rows of a file while reading it, and read every GeoParquet page encoding ([#831](https://github.com/honua-io/honua-sdk-dotnet/issues/831)) ([4b3e8f0](https://github.com/honua-io/honua-sdk-dotnet/commit/4b3e8f0354978273f14342e1286e5ace772215c3))
* send a long OData filter in a batch request and read a long id list in parts ([#862](https://github.com/honua-io/honua-sdk-dotnet/issues/862)) ([1d0d527](https://github.com/honua-io/honua-sdk-dotnet/commit/1d0d527480a0bf5411633210316911a1db8294a6))
* Snappy GeoParquet, LZW/ZSTD COG decoding, and anonymous GeoServices discovery (NET-086, NET-089) ([724deea](https://github.com/honua-io/honua-sdk-dotnet/commit/724deeacac18ad04fccea7bd435ca1ed48a4c85e))
* Stage 2 bundle (auth fail-closed, GRS80/UTM EPSG codes, llms.txt, net11.0 README notes) ([2ac4a42](https://github.com/honua-io/honua-sdk-dotnet/commit/2ac4a42da39b6362db149133c53fc375beff98ee))
* state the coordinate system of every query result ([#827](https://github.com/honua-io/honua-sdk-dotnet/issues/827)) ([6a713e1](https://github.com/honua-io/honua-sdk-dotnet/commit/6a713e1f4df2fcb834edc960ccf39b2bd9e500c8))


### Bug Fixes

* a failed deploy plan or map export no longer says it may have changed data ([#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([6c9a861](https://github.com/honua-io/honua-sdk-dotnet/commit/6c9a861e220e9855192cf07b9c6c9d2341db5d00))
* a failed token request never says that a write may have committed ([#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([4240a35](https://github.com/honua-io/honua-sdk-dotnet/commit/4240a353865735dfd30ced3a198830f52d463951))
* a gRPC call keeps its status when the server's explanation does not arrive ([#869](https://github.com/honua-io/honua-sdk-dotnet/issues/869)) ([950020c](https://github.com/honua-io/honua-sdk-dotnet/commit/950020cf422a5d3608b44cdb2718a5321b48eaec))
* a gRPC sign-in that gets no answer fails with the Authentication kind ([#866](https://github.com/honua-io/honua-sdk-dotnet/issues/866)) ([9bf77c5](https://github.com/honua-io/honua-sdk-dotnet/commit/9bf77c5a7cb697883f5739b341040c3f98244537))
* a low limit of a GeoParquet payload does not refuse its larger pages ([#874](https://github.com/honua-io/honua-sdk-dotnet/issues/874)) ([31a5fda](https://github.com/honua-io/honua-sdk-dotnet/commit/31a5fdaeb4610f4cde689b84d73f8b241e9dabd3))
* a paged read does not end while the server's total says that rows remain ([#870](https://github.com/honua-io/honua-sdk-dotnet/issues/870)) ([0ba710c](https://github.com/honua-io/honua-sdk-dotnet/commit/0ba710c3540e39626f943a4a5a6c13bdee04bb63))
* a sign-in that fails after a lost reply says that the write may have committed ([#866](https://github.com/honua-io/honua-sdk-dotnet/issues/866)) ([e4e8d73](https://github.com/honua-io/honua-sdk-dotnet/commit/e4e8d73cc6ee6076185eb23591ac38b4482801e9))
* a sign-in that the token server refuses after a lost reply says that the write may have committed ([#866](https://github.com/honua-io/honua-sdk-dotnet/issues/866)) ([1d84288](https://github.com/honua-io/honua-sdk-dotnet/commit/1d84288ad9a0d6f5997b2f4f19fe4adf8bb15be8))
* accept a stream event again after a full buffer refused it ([8f060af](https://github.com/honua-io/honua-sdk-dotnet/commit/8f060afcb0b8bc37b875900a51057781c83a7781)), closes [#888](https://github.com/honua-io/honua-sdk-dotnet/issues/888) [#890](https://github.com/honua-io/honua-sdk-dotnet/issues/890)
* **admin:** accept null for database and vitals errorRate ([#959](https://github.com/honua-io/honua-sdk-dotnet/issues/959)) ([44d6ecd](https://github.com/honua-io/honua-sdk-dotnet/commit/44d6ecd9f26afb2b1f2cc862253d0486283122eb))
* **admin:** answer what was asked in catalog, geocoding, list and export calls ([1e00226](https://github.com/honua-io/honua-sdk-dotnet/commit/1e00226f2595eaf49651e9a10deb6810a06f1120)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** list the layers of a service that spans several connections ([1dfe1ad](https://github.com/honua-io/honua-sdk-dotnet/commit/1dfe1ad47e3ad74875de5e615d9b892a6a40f26b)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** match batch geocoding results to the ids that were sent ([8e361aa](https://github.com/honua-io/honua-sdk-dotnet/commit/8e361aac86ffac3c4326b0c289b95b4bf711c1dc)), closes [#901](https://github.com/honua-io/honua-sdk-dotnet/issues/901)
* **admin:** name the service for every connection that cannot be read ([7a14b38](https://github.com/honua-io/honua-sdk-dotnet/commit/7a14b38b423902a1fa886b5b33a826a05a0c87f3)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** name the service whose layers cannot be read ([2936d56](https://github.com/honua-io/honua-sdk-dotnet/commit/2936d561abb641b615f2433a73e926e4a68d56cd)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** read catalog errors that the server sends with HTTP 200 ([9504192](https://github.com/honua-io/honua-sdk-dotnet/commit/9504192ee06c05ca6e5127abad35668ce65c5db6)), closes [#902](https://github.com/honua-io/honua-sdk-dotnet/issues/902)
* **admin:** read layers only for the services that a query asks for ([981dd3a](https://github.com/honua-io/honua-sdk-dotnet/commit/981dd3aaf62fe8dca43c6c1d80f16df73884715c)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** refuse an unset country code before the request ([9bd2dbd](https://github.com/honua-io/honua-sdk-dotnet/commit/9bd2dbd3a94e1549d12d7c05466b24fea408905c)), closes [#903](https://github.com/honua-io/honua-sdk-dotnet/issues/903)
* **admin:** refuse published layers without ServiceLayerIndex ([#958](https://github.com/honua-io/honua-sdk-dotnet/issues/958)) ([de834d7](https://github.com/honua-io/honua-sdk-dotnet/commit/de834d7d9f2907c0646be12f651b168718e92fea))
* **admin:** report skipped inactive connections when layers are missing ([#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([a0f5f0d](https://github.com/honua-io/honua-sdk-dotnet/commit/a0f5f0db5b22ed2b9374e12ee0012ca21d5a3972))
* **admin:** select tables with the geometry filter None ([cb44391](https://github.com/honua-io/honua-sdk-dotnet/commit/cb443916569c5910beaf1a04f42ebda37b022390)), closes [#904](https://github.com/honua-io/honua-sdk-dotnet/issues/904)
* **admin:** send the country filter that the server reads in every geocoding call ([1a1d158](https://github.com/honua-io/honua-sdk-dotnet/commit/1a1d158a980205af1f8672cb93f8c1d2aa3b853c)), closes [#903](https://github.com/honua-io/honua-sdk-dotnet/issues/903)
* **admin:** stream the whole operations timeline and read any STAC property ([8ada076](https://github.com/honua-io/honua-sdk-dotnet/commit/8ada0766ce8e9e2691f717163d7f2283b1e95b5d)), closes [#918](https://github.com/honua-io/honua-sdk-dotnet/issues/918)
* **ai:** enforce TotalTimeout while reading MCP event streams ([#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([dc01447](https://github.com/honua-io/honua-sdk-dotnet/commit/dc01447cb1945fcaa804ba928a2ddee881d175ff))
* **ai:** expose catalog layer ids, nextOffset/totalCount, tool-parity suite, and typo suggestions ([61a1773](https://github.com/honua-io/honua-sdk-dotnet/commit/61a1773be513b92817a01f84f63caddbcf72d2d9))
* **ai:** expose catalog layer ids, query nextOffset/totalCount, and clarify tool schema docs ([cf427a2](https://github.com/honua-io/honua-sdk-dotnet/commit/cf427a290b84154aa4e0c2a8c428e630281fc596))
* **ai:** keep the job id and status of an answer that is too large ([e288a78](https://github.com/honua-io/honua-sdk-dotnet/commit/e288a78eede2b21b11569d6f81cbbfcd55d61b2e)), closes [#916](https://github.com/honua-io/honua-sdk-dotnet/issues/916)
* **ai:** preserve base address path prefix in MCP requests ([#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([dfa3904](https://github.com/honua-io/honua-sdk-dotnet/commit/dfa390419198ece79bc27416e3bbb34032d9ddd6))
* **ai:** remove credentials from the name of a link in a failed answer ([175885f](https://github.com/honua-io/honua-sdk-dotnet/commit/175885fc5093a08a84e6dc31f4f94ef383468476)), closes [#916](https://github.com/honua-io/honua-sdk-dotnet/issues/916)
* **ai:** report recent errors cut to a requested limit as partial ([#820](https://github.com/honua-io/honua-sdk-dotnet/issues/820)) ([1388677](https://github.com/honua-io/honua-sdk-dotnet/commit/1388677650a4f4ba07cfd0245c3e99e62127c40a))
* **ai:** run approved writes as approved and read MCP answers as they arrive ([2da385b](https://github.com/honua-io/honua-sdk-dotnet/commit/2da385b221f420515b98b3e782ad2ef074a00a9e)), closes [#916](https://github.com/honua-io/honua-sdk-dotnet/issues/916)
* **ai:** update AgentToolkitOriginTests for parity tools and guard nullable Data in tests ([1396aa1](https://github.com/honua-io/honua-sdk-dotnet/commit/1396aa16b0833b039b990765678fffbf7fee7fe9))
* apply the page size limit to every OGC API Features read, and keep no comment text ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([4873e02](https://github.com/honua-io/honua-sdk-dotnet/commit/4873e02ba63a9ac7aa8c5d3540ed86161719d0b6))
* ask for FlatGeobuf by the format name that the server accepts ([#852](https://github.com/honua-io/honua-sdk-dotnet/issues/852)) ([3ec919c](https://github.com/honua-io/honua-sdk-dotnet/commit/3ec919ceab6f8f4d9c9843d469c086e7b1efeaeb))
* **auth:** fail closed when credentials lack an absolute base address (NET-062) ([7377132](https://github.com/honua-io/honua-sdk-dotnet/commit/737713218d0afa8b8886f6754c7383327e027b23))
* avoid wrapping unknown-CRS bounds and land client/test fixes ([#938](https://github.com/honua-io/honua-sdk-dotnet/issues/938), [#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([9208c98](https://github.com/honua-io/honua-sdk-dotnet/commit/9208c985826001d214ff7459cdb66f4169c516cd))
* bound the time to mask a refused scene session ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([882f9ec](https://github.com/honua-io/honua-sdk-dotnet/commit/882f9eccefcae46fd281f1096e10a2bf42695e38))
* check the length of an event before joining its lines ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([ab9618e](https://github.com/honua-io/honua-sdk-dotnet/commit/ab9618ead74325d34a0dc72ffc191ec2786aeec8))
* check the size of every Zarr chunk whose type is known ([#898](https://github.com/honua-io/honua-sdk-dotnet/issues/898), [#899](https://github.com/honua-io/honua-sdk-dotnet/issues/899)) ([8d53934](https://github.com/honua-io/honua-sdk-dotnet/commit/8d539346b7103654430c245ce5f942124c10f231))
* **ci:** narrow top-level workflow token permissions ([#1001](https://github.com/honua-io/honua-sdk-dotnet/issues/1001)) ([09980df](https://github.com/honua-io/honua-sdk-dotnet/commit/09980dffff717c93b0e59ff7ffdbacf99d2a296e))
* **ci:** retry transient HTTP failures when fetching test server fixtures ([#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([a179bba](https://github.com/honua-io/honua-sdk-dotnet/commit/a179bba6757842a2e53a686947e46a575721c6b2))
* class a job answer that breaks the contract as an invalid response, and hide every secret in a refused scene session ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([c6a6d6f](https://github.com/honua-io/honua-sdk-dotnet/commit/c6a6d6f516eed69f3ed24fcbe41bfc7c50e319ec))
* class and retry a gRPC call that gets a plain HTTP error like the same REST failure ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([b998498](https://github.com/honua-io/honua-sdk-dotnet/commit/b998498d19dc95ca4c438a927587550d1d9fa4ba))
* class gRPC Internal and Unknown like an HTTP 500, and keep the reason a scene session is refused ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([e2c917a](https://github.com/honua-io/honua-sdk-dotnet/commit/e2c917a543cb5726f444d17d6f8dd9888ce1259c))
* classify refused geometry, trimmed repeats and errors during cancellation ([#800](https://github.com/honua-io/honua-sdk-dotnet/issues/800), [#802](https://github.com/honua-io/honua-sdk-dotnet/issues/802), [#804](https://github.com/honua-io/honua-sdk-dotnet/issues/804), [#814](https://github.com/honua-io/honua-sdk-dotnet/issues/814)) ([2990b1f](https://github.com/honua-io/honua-sdk-dotnet/commit/2990b1f21cbf84925fed17a310f00305d02ea31b))
* **cli:** raise DiagnosticSanitizer regex timeout to 1s under coverage; trim duplicate README phrase ([a85d049](https://github.com/honua-io/honua-sdk-dotnet/commit/a85d049dc4818dbf0232d0d9aadd5113e62a7504))
* **cli:** raise DiagnosticSanitizer regex timeout to 1s under coverage; trim duplicate README phrase ([cb674be](https://github.com/honua-io/honua-sdk-dotnet/commit/cb674be6d7665e73096a57e8541385596b1c4d9c))
* **cli:** validate export --output and reject dot-segment collection ids (NET-141) ([80f614b](https://github.com/honua-io/honua-sdk-dotnet/commit/80f614b451d5f7983300f78c5ae32f9634a28baf))
* close the gaps found in review of the read path ([42d44df](https://github.com/honua-io/honua-sdk-dotnet/commit/42d44df7dda8fcc038f6fb2fdc05e8bbe12bf0ea))
* **cog:** read extents over UTM rasters and name the CRS of geocentric files ([#837](https://github.com/honua-io/honua-sdk-dotnet/issues/837)) ([799ea05](https://github.com/honua-io/honua-sdk-dotnet/commit/799ea05b952ce7ab8b5b2672d68a123ad335af05))
* **cog:** restart a PMTiles read when the archive validator appears or disappears ([#838](https://github.com/honua-io/honua-sdk-dotnet/issues/838)) ([fd44946](https://github.com/honua-io/honua-sdk-dotnet/commit/fd44946cf6e67023b3d3de9d679d658f9d17849d))
* compare a time of day that is written with AM or PM ([#864](https://github.com/honua-io/honua-sdk-dotnet/issues/864)) ([f6bf942](https://github.com/honua-io/honua-sdk-dotnet/commit/f6bf942dd0287554f8856c8448e58a8da547d885))
* compare every client and command with the pinned server's routes ([d40d9fc](https://github.com/honua-io/honua-sdk-dotnet/commit/d40d9fcbc651c74ad7c4936b86504b1b07cea33e)), closes [#919](https://github.com/honua-io/honua-sdk-dotnet/issues/919)
* compare file times as times and end a long ID list with a true answer ([#828](https://github.com/honua-io/honua-sdk-dotnet/issues/828), [#831](https://github.com/honua-io/honua-sdk-dotnet/issues/831)) ([badb8f8](https://github.com/honua-io/honua-sdk-dotnet/commit/badb8f807c0c5c5cb852f7768402d156c860aa6c))
* compare the last nanoseconds of a day as that day ([#864](https://github.com/honua-io/honua-sdk-dotnet/issues/864)) ([a7c800a](https://github.com/honua-io/honua-sdk-dotnet/commit/a7c800a222b9b2416b23d55102191072e5e231c0))
* compare the length of an event without overflow ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([22891bf](https://github.com/honua-io/honua-sdk-dotnet/commit/22891bf0b4d1d00eeeb7952b4ccc829a99a54c74))
* **console-share:** call the share routes that the server serves ([2eebe31](https://github.com/honua-io/honua-sdk-dotnet/commit/2eebe315f6e910079a9ee6b463c00b5f2221a5bb)), closes [#917](https://github.com/honua-io/honua-sdk-dotnet/issues/917)
* decode or refuse every codec and filter of a Zarr chunk ([#899](https://github.com/honua-io/honua-sdk-dotnet/issues/899), [#898](https://github.com/honua-io/honua-sdk-dotnet/issues/898), [#808](https://github.com/honua-io/honua-sdk-dotnet/issues/808)) ([61ec4bf](https://github.com/honua-io/honua-sdk-dotnet/commit/61ec4bf6b3a9c2b89600ccfa2597e095800c5608))
* deliver each apply event as it arrives and limit the size of feature pages ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([8aead89](https://github.com/honua-io/honua-sdk-dotnet/commit/8aead89b63e45765725216af7e53ff700fde19b2))
* deliver only the changes of the layer that was subscribed ([16ede63](https://github.com/honua-io/honua-sdk-dotnet/commit/16ede63899493742f8d7da7747f5accf79949381)), closes [#894](https://github.com/honua-io/honua-sdk-dotnet/issues/894)
* detect errors that name a feature, name the rejected server, and check the shared options ([#829](https://github.com/honua-io/honua-sdk-dotnet/issues/829), [#842](https://github.com/honua-io/honua-sdk-dotnet/issues/842), [#843](https://github.com/honua-io/honua-sdk-dotnet/issues/843)) ([6f2f5fd](https://github.com/honua-io/honua-sdk-dotnet/commit/6f2f5fde6e903e9f193189e813622e2988294856))
* do not count a long keep-alive comment as an apply event, and test the size limit of each client ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([da02975](https://github.com/honua-io/honua-sdk-dotnet/commit/da02975b3d2a7899d7ccafd7e47fd7e8aa32aab6))
* do not follow a redirect of a native gRPC call ([#861](https://github.com/honua-io/honua-sdk-dotnet/issues/861)) ([9dea354](https://github.com/honua-io/honua-sdk-dotnet/commit/9dea354456852a16e06b34928825892e83582042))
* download every replica page after a checkpoint ([2e3ae8d](https://github.com/honua-io/honua-sdk-dotnet/commit/2e3ae8d9ce6f0e5e43b76172c1d51eb48ea5ce78)), closes [#887](https://github.com/honua-io/honua-sdk-dotnet/issues/887)
* end every request that waits for a scene token when the session is disposed ([#905](https://github.com/honua-io/honua-sdk-dotnet/issues/905), [#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([a019cbf](https://github.com/honua-io/honua-sdk-dotnet/commit/a019cbff191aab397d3fcbb456707d0710c87a44))
* every paged read ends, and MaxPages always marks the last page ([b290f3a](https://github.com/honua-io/honua-sdk-dotnet/commit/b290f3a8069e9d3e00129c85ba0c585ac3ecdd30)), closes [#870](https://github.com/honua-io/honua-sdk-dotnet/issues/870)
* examine every named value of a refused scene session ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([d55f99b](https://github.com/honua-io/honua-sdk-dotnet/commit/d55f99be4b811a7b3ed5614b447fce5c4578ace9))
* **field:** compare dates and times in visibility rules ([#791](https://github.com/honua-io/honua-sdk-dotnet/issues/791)) ([e7f3325](https://github.com/honua-io/honua-sdk-dotnet/commit/e7f332503fe6f150886c4ddc90ad906fa72c48cb))
* **field:** compare typed answers and dates, and write the shapefile coordinate system ([#789](https://github.com/honua-io/honua-sdk-dotnet/issues/789), [#790](https://github.com/honua-io/honua-sdk-dotnet/issues/790), [#791](https://github.com/honua-io/honua-sdk-dotnet/issues/791), [#792](https://github.com/honua-io/honua-sdk-dotnet/issues/792)) ([104d95d](https://github.com/honua-io/honua-sdk-dotnet/commit/104d95dcadd0b81c612d25ab1ff4ede09e792cab))
* **field:** compare typed answers when looking for duplicate records ([#790](https://github.com/honua-io/honua-sdk-dotnet/issues/790)) ([9b4cfff](https://github.com/honua-io/honua-sdk-dotnet/commit/9b4cfff7b3e18a928ae6ad542938ed9ac589bb65))
* **field:** do not read a UTC offset as the year of a date ([#791](https://github.com/honua-io/honua-sdk-dotnet/issues/791)) ([fa6954a](https://github.com/honua-io/honua-sdk-dotnet/commit/fa6954a58fc4f7532742b173c92bfbe095857b92))
* **field:** do not read text without a year as a date, or a padded code as a number ([#790](https://github.com/honua-io/honua-sdk-dotnet/issues/790), [#791](https://github.com/honua-io/honua-sdk-dotnet/issues/791)) ([053a02e](https://github.com/honua-io/honua-sdk-dotnet/commit/053a02e70ecc6d8e98ac7ae34a274fbfc7a45623))
* **field:** export form fields named like a record column ([0df97cc](https://github.com/honua-io/honua-sdk-dotnet/commit/0df97cc236637d3827eb3b822c4e8c4e6b46a875)), closes [#915](https://github.com/honua-io/honua-sdk-dotnet/issues/915)
* **field:** import a record whose geometry is empty and list its coordinates ([4d2b6c9](https://github.com/honua-io/honua-sdk-dotnet/commit/4d2b6c95e75762ad0ce28924228b3636a90ca9dc)), closes [#914](https://github.com/honua-io/honua-sdk-dotnet/issues/914)
* **field:** import every GeoJSON geometry and report the records that cannot be read ([4492e0c](https://github.com/honua-io/honua-sdk-dotnet/commit/4492e0c7423058fbdddd0f369cef375dd850613d)), closes [#914](https://github.com/honua-io/honua-sdk-dotnet/issues/914)
* **field:** keep every chosen value and list the columns an import drops ([573c76f](https://github.com/honua-io/honua-sdk-dotnet/commit/573c76f1da2a72ed87179d93278d1f5f8d137d22)), closes [#914](https://github.com/honua-io/honua-sdk-dotnet/issues/914)
* **field:** keep exported names stable across records and match numbers only by plain digits ([#790](https://github.com/honua-io/honua-sdk-dotnet/issues/790), [#792](https://github.com/honua-io/honua-sdk-dotnet/issues/792)) ([f03d3e6](https://github.com/honua-io/honua-sdk-dotnet/commit/f03d3e67ccb590192baddef684c6fc9883c9ddb6))
* **field:** preserve 3D point height on GeoJSON import ([#951](https://github.com/honua-io/honua-sdk-dotnet/issues/951)) ([93d84a7](https://github.com/honua-io/honua-sdk-dotnet/commit/93d84a7729d17dd417da6d13887eb67373544df7))
* **field:** read a date only when it names its year, and keep signed padded codes as text ([#790](https://github.com/honua-io/honua-sdk-dotnet/issues/790), [#791](https://github.com/honua-io/honua-sdk-dotnet/issues/791)) ([3264620](https://github.com/honua-io/honua-sdk-dotnet/commit/32646202b9590da143ee5876405dbe9fe0273a81))
* **field:** read every dictionary answer, compare written dates and keep export names distinct ([#792](https://github.com/honua-io/honua-sdk-dotnet/issues/792)) ([27ec909](https://github.com/honua-io/honua-sdk-dotnet/commit/27ec9093656ac6f2d1e31081ed2c7f86cc63dab8))
* **field:** write the coordinate system file of a Shapefile export ([#789](https://github.com/honua-io/honua-sdk-dotnet/issues/789)) ([39c90de](https://github.com/honua-io/honua-sdk-dotnet/commit/39c90de035e1e418b03d09fc4a17caf281909c90))
* **geometry,cli:** use epsilon float checks and Path.Join for CodeQL alerts ([a98fbd3](https://github.com/honua-io/honua-sdk-dotnet/commit/a98fbd3d362e82e9952159ed933132e94c2f3eb0))
* **geometry:** avoid empty branch in MatchesLikePattern (S108) ([a59fa0b](https://github.com/honua-io/honua-sdk-dotnet/commit/a59fa0bfa612c9ec9d73061ee030a454d5494be7))
* **geometry:** clamp MaxPageBytes, guard footer/chunk bounds, skip weak If-Match (NET-140) ([4a513cd](https://github.com/honua-io/honua-sdk-dotnet/commit/4a513cd45ae6018b7a7d556c2a1b8b588a69edeb))
* **geometry:** distinguish antipodal from coincident when sinSigma is near zero ([9f33161](https://github.com/honua-io/honua-sdk-dotnet/commit/9f33161d9f90f8a7780ee5ade0092f4352e07b8a))
* **geometry:** do not wrap unknown-CRS GeoParquet swapped bounds as degrees ([#938](https://github.com/honua-io/honua-sdk-dotnet/issues/938)) ([fcbdc2a](https://github.com/honua-io/honua-sdk-dotnet/commit/fcbdc2a774baeb4282497a6a5ab517df1fa4ede2))
* **geometry:** keep the bounds of a GML geometry apart from its positions ([#799](https://github.com/honua-io/honua-sdk-dotnet/issues/799)) ([7d757b1](https://github.com/honua-io/honua-sdk-dotnet/commit/7d757b180ae43469030d7140d849bae418b1568b))
* **geometry:** read compound CRS URNs and URIs by their horizontal part ([#798](https://github.com/honua-io/honua-sdk-dotnet/issues/798)) ([f14c15f](https://github.com/honua-io/honua-sdk-dotnet/commit/f14c15fdb2fadf0e07c462eeb07e47bcc9a063fe))
* **geometry:** read early nanosecond timestamps, refuse malformed compound names and prefer the inherited GML name ([#798](https://github.com/honua-io/honua-sdk-dotnet/issues/798), [#799](https://github.com/honua-io/honua-sdk-dotnet/issues/799), [#836](https://github.com/honua-io/honua-sdk-dotnet/issues/836), [#837](https://github.com/honua-io/honua-sdk-dotnet/issues/837)) ([ffd1c35](https://github.com/honua-io/honua-sdk-dotnet/commit/ffd1c3554b1e35a5bdd562777051ffebb325b529))
* **geometry:** read GeoParquet timestamps as ISO 8601 text ([#836](https://github.com/honua-io/honua-sdk-dotnet/issues/836)) ([d4a0bf3](https://github.com/honua-io/honua-sdk-dotnet/commit/d4a0bf3b8d9a03984e276f94c572677fe94f4775))
* **geometry:** read GML positions by the nearest coordinate system name ([#799](https://github.com/honua-io/honua-sdk-dotnet/issues/799)) ([f76f5c1](https://github.com/honua-io/honua-sdk-dotnet/commit/f76f5c1ea6e8c5b37db2c642b7aed2030c46b578))
* **geometry:** read projected coordinates in the order their URN or URI declares ([#797](https://github.com/honua-io/honua-sdk-dotnet/issues/797)) ([1104141](https://github.com/honua-io/honua-sdk-dotnet/commit/1104141cdca59db7d7443f8051d87a3e9431e74b))
* **geometry:** refuse a GML geometry whose parts use different height systems ([#798](https://github.com/honua-io/honua-sdk-dotnet/issues/798), [#799](https://github.com/honua-io/honua-sdk-dotnet/issues/799)) ([9421112](https://github.com/honua-io/honua-sdk-dotnet/commit/94211125aaa67c96fabf679485a5937988fcedc5))
* **geometry:** refuse short plain pages and envelopes without known bounds ([#938](https://github.com/honua-io/honua-sdk-dotnet/issues/938)) ([6d9e718](https://github.com/honua-io/honua-sdk-dotnet/commit/6d9e7180cbedc944cd42d6932fc0b9475b0e3dd9))
* **geoservices:** read the whole layer when the server caps pages without saying so ([#943](https://github.com/honua-io/honua-sdk-dotnet/issues/943)) ([88ab791](https://github.com/honua-io/honua-sdk-dotnet/commit/88ab7912df3ae1e421f31cc10f77346a2ae6b683))
* **geoservices:** report the end when an empty page follows a marked one ([#943](https://github.com/honua-io/honua-sdk-dotnet/issues/943)) ([d25a201](https://github.com/honua-io/honua-sdk-dotnet/commit/d25a201febb3110524dc0552687cde3cc8edaec7))
* **geoservices:** send GeoJSON geometry as GeoServices JSON in every edit ([#802](https://github.com/honua-io/honua-sdk-dotnet/issues/802)) ([958a0cc](https://github.com/honua-io/honua-sdk-dotnet/commit/958a0cca6ef0eb29805db6d38f062e30320b4b4d))
* **geoservices:** stop an ID selection once every row has arrived ([#943](https://github.com/honua-io/honua-sdk-dotnet/issues/943)) ([efc7700](https://github.com/honua-io/honua-sdk-dotnet/commit/efc7700dcdb1b639eff5c45d42c574d9739d0c96))
* give a custom step its layer in the input the layer names ([#908](https://github.com/honua-io/honua-sdk-dotnet/issues/908)) ([4d8a787](https://github.com/honua-io/honua-sdk-dotnet/commit/4d8a7875564a5f611d55f2e5b837cc69f34026de))
* give a plain HTTP error on a gRPC call the kind of that HTTP error ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([b3d2151](https://github.com/honua-io/honua-sdk-dotnet/commit/b3d21513bf902c4b284c35e3987fc7dc6f7aa6ec))
* **grpc,offline:** keep an edit of unknown outcome queued, within one timeout ([5b4ea44](https://github.com/honua-io/honua-sdk-dotnet/commit/5b4ea445b9734466e0471ffbfef281aa1e1f215b))
* **grpc:** read a replica download in pages that the server accepts ([#941](https://github.com/honua-io/honua-sdk-dotnet/issues/941)) ([606c0a2](https://github.com/honua-io/honua-sdk-dotnet/commit/606c0a289a38dcdadfcc04efd922a5dded31414c))
* **grpc:** restore literal ProviderName for certification scanner ([779b0b6](https://github.com/honua-io/honua-sdk-dotnet/commit/779b0b6eb9554f45eec40b07788ac3dcae39a830))
* **grpc:** send a keyed edit again after a lost reply and report its true outcome ([3c07b01](https://github.com/honua-io/honua-sdk-dotnet/commit/3c07b01e17c48ff235be4dfafcae6c27987e13d0))
* harden Snappy bounds checks and nested folder validation (NET-086, NET-089) ([e0a5467](https://github.com/honua-io/honua-sdk-dotnet/commit/e0a5467d87ea6e3c1ddc2282cc183853005cdd67))
* hide a credential of a refused scene session in any part of its value, and report no commit ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823), [#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([2611a96](https://github.com/honua-io/honua-sdk-dotnet/commit/2611a96e83bb8d57f9a6beda9db37318e5a4107a))
* hide a quoted bearer credential in the reason of a refused scene session ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([bb3e1fe](https://github.com/honua-io/honua-sdk-dotnet/commit/bb3e1fe21d588350d52b01bbc9af445b2b4348f4))
* hide the credential of a refused scene session in every spelling and keep ordinary words ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([36e847f](https://github.com/honua-io/honua-sdk-dotnet/commit/36e847f6fb39699bbdfb60840353ffbcfdc26fcf))
* hide the whole refusal when its token is not readable, and accept the largest limits ([#820](https://github.com/honua-io/honua-sdk-dotnet/issues/820), [#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823), [#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841), [#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([05f5412](https://github.com/honua-io/honua-sdk-dotnet/commit/05f54128bb5aa5ef76ae8ee0abdd68d61b3614fb))
* hold assets with a valid token back for five seconds at most ([#905](https://github.com/honua-io/honua-sdk-dotnet/issues/905), [#906](https://github.com/honua-io/honua-sdk-dotnet/issues/906), [#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([9c61829](https://github.com/honua-io/honua-sdk-dotnet/commit/9c618290afb3d949a9a79a54325b4a9e6f03b9a3))
* hold every client to its time limits and send edits of deleted features to review ([#896](https://github.com/honua-io/honua-sdk-dotnet/issues/896)) ([acb1d78](https://github.com/honua-io/honua-sdk-dotnet/commit/acb1d78b020bcf40fe6f1f0bd77f77246399ee65))
* honour the address a client was opened with ([#830](https://github.com/honua-io/honua-sdk-dotnet/issues/830)) ([362739a](https://github.com/honua-io/honua-sdk-dotnet/commit/362739a265f41cc7973af509e4c76e34f99df503))
* identify an update by one object ID and state the unit of dwell events ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877), [#878](https://github.com/honua-io/honua-sdk-dotnet/issues/878)) ([cb388ad](https://github.com/honua-io/honua-sdk-dotnet/commit/cb388ad9003a5828b54a62bc04075f062d148cd5))
* image service statistics send the area of interest and refuse options without a parameter ([#897](https://github.com/honua-io/honua-sdk-dotnet/issues/897)) ([47cb907](https://github.com/honua-io/honua-sdk-dotnet/commit/47cb9077f9fdcdde10ac9b835166a589e25d2d17))
* keep an update behind an add that has only a local OBJECTID attribute ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877)) ([95df5d9](https://github.com/honua-io/honua-sdk-dotnet/commit/95df5d97c5b6fe27097bd89346a45bcdb7472b74))
* keep credentials, secrets and server text where they belong ([bdf1340](https://github.com/honua-io/honua-sdk-dotnet/commit/bdf1340387ec8c1e4789ac4ae004554b3260b351)), closes [#883](https://github.com/honua-io/honua-sdk-dotnet/issues/883)
* keep edits of a feature whose add failed next to that add ([#896](https://github.com/honua-io/honua-sdk-dotnet/issues/896)) ([382f421](https://github.com/honua-io/honua-sdk-dotnet/commit/382f4216238dca8037cbeb114f3ca4066000899b))
* keep every detail of a server error and raise one sent with a success status ([#829](https://github.com/honua-io/honua-sdk-dotnet/issues/829)) ([4928ab2](https://github.com/honua-io/honua-sdk-dotnet/commit/4928ab25e97e2270118d747e4d0d2a6eac7e7ab5))
* keep every request on the host of the configured address ([b971ae0](https://github.com/honua-io/honua-sdk-dotnet/commit/b971ae0cd24c9c6b0741b231e805c25e0f5439b2))
* keep finished chain steps, scene hosts and callback errors visible ([#932](https://github.com/honua-io/honua-sdk-dotnet/issues/932)) ([b4191c5](https://github.com/honua-io/honua-sdk-dotnet/commit/b4191c518726ad7085ebe1bada0084e0ce412221))
* keep limits that no runtime can hold, and invalid content types, from raising runtime errors ([#874](https://github.com/honua-io/honua-sdk-dotnet/issues/874)) ([c767739](https://github.com/honua-io/honua-sdk-dotnet/commit/c767739e90bd70f676d65e3237fb28a8bab65ace))
* keep offline edits through any outage and keep refused edits ([#895](https://github.com/honua-io/honua-sdk-dotnet/issues/895)) ([a685397](https://github.com/honua-io/honua-sdk-dotnet/commit/a685397f44658ebbfaf13f0e8f1a58deda090949))
* keep only the explanation of a refused scene session and hide every other value ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([c89d4f6](https://github.com/honua-io/honua-sdk-dotnet/commit/c89d4f6f195763baef556d551a449839d479d378))
* keep only the root of a member path readable in a refused scene session ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([a9e5c86](https://github.com/honua-io/honua-sdk-dotnet/commit/a9e5c86022bcc3757e8c70d5822e92ee1ae12e00))
* keep the coordinate system of a page when its rows are typed ([#827](https://github.com/honua-io/honua-sdk-dotnet/issues/827)) ([7e91779](https://github.com/honua-io/honua-sdk-dotnet/commit/7e91779824015ddb35b48d3f1e0e65f24cca968e))
* keep the extent of a single GML feature that holds a collection ([#913](https://github.com/honua-io/honua-sdk-dotnet/issues/913)) ([e6b3dec](https://github.com/honua-io/honua-sdk-dotnet/commit/e6b3dec6cac73f66d9072ddeb0b3ec160520bf77))
* keep the kind of a retryable HTTP error on a gRPC call ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([046722e](https://github.com/honua-io/honua-sdk-dotnet/commit/046722e5560b9ed1d7f21b025beccbff66ec0444))
* keep the layer description of a collected gRPC result ([33ce6aa](https://github.com/honua-io/honua-sdk-dotnet/commit/33ce6aaf9945eca89c8a0e0b44a1937abcb14fc9))
* keep the meaning of gRPC edits, rows and coordinates ([71a910b](https://github.com/honua-io/honua-sdk-dotnet/commit/71a910bafbeef727e1c66d8d474c372a919c08de)), closes [#890](https://github.com/honua-io/honua-sdk-dotnet/issues/890)
* keep the member path and a nested correlation ID of a refused scene session readable ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([aa7464d](https://github.com/honua-io/honua-sdk-dotnet/commit/aa7464d0c499e00835428415368b69de3e63a1a9))
* keep the order and local value of an update named by its OBJECTID attribute ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877)) ([3632c67](https://github.com/honua-io/honua-sdk-dotnet/commit/3632c677e1f479c244caeca45eebdc5591b04f8c))
* keep the scale of GeoParquet decimals and the unknown CRS of a file ([#910](https://github.com/honua-io/honua-sdk-dotnet/issues/910), [#911](https://github.com/honua-io/honua-sdk-dotnet/issues/911), [#807](https://github.com/honua-io/honua-sdk-dotnet/issues/807)) ([efa4034](https://github.com/honua-io/honua-sdk-dotnet/commit/efa40348fbc375e1b0b9f713d8178cb86b64b55d))
* keep the server's explanation when a gRPC call gets an answer that is not gRPC ([#869](https://github.com/honua-io/honua-sdk-dotnet/issues/869)) ([7e71b1e](https://github.com/honua-io/honua-sdk-dotnet/commit/7e71b1ed2d7e7dc5513d8949adf3713c13ea8e01))
* keep the unit of a buffered fence that is measured in degrees ([#878](https://github.com/honua-io/honua-sdk-dotnet/issues/878)) ([a0850f3](https://github.com/honua-io/honua-sdk-dotnet/commit/a0850f3c7ed3e70d6c302292258d74cc109b5c1a))
* leave user information out of every message about a link ([#842](https://github.com/honua-io/honua-sdk-dotnet/issues/842)) ([8c0d15c](https://github.com/honua-io/honua-sdk-dotnet/commit/8c0d15c2de803328e73ea926fc117b61aa2e53e7))
* let many threads use a geometry factory for the first time ([#922](https://github.com/honua-io/honua-sdk-dotnet/issues/922)) ([4cef7c4](https://github.com/honua-io/honua-sdk-dotnet/commit/4cef7c41fe8a849f7c40fb23265ca30d1e26f2bf))
* mask credentials in refused scene session errors by their shape as well as their name ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([b5913ec](https://github.com/honua-io/honua-sdk-dotnet/commit/b5913ec36fff1828ea23c356639f7289982c1301))
* **media:** harden COG/PMTiles bounds and validator stability, AI presigned query redaction, STAC GET headers, and WCS corner parsing ([2f33e20](https://github.com/honua-io/honua-sdk-dotnet/commit/2f33e20b0a38ab4729030d418a7af49ba35db8ac))
* **media:** harden COG/PMTiles bounds and validator stability, AI presigned query redaction, STAC GET headers, and WCS corner parsing ([2b2d0df](https://github.com/honua-io/honua-sdk-dotnet/commit/2b2d0df2a6f756f837262ff6656b82be78e8d73f))
* name an incomplete page read by the protocol that was read ([#806](https://github.com/honua-io/honua-sdk-dotnet/issues/806)) ([9ef3cbd](https://github.com/honua-io/honua-sdk-dotnet/commit/9ef3cbd9378989b1640805d3ad1930f9d7c9dd6f))
* never say that a call which only reads may have committed a write ([#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([54f99bf](https://github.com/honua-io/honua-sdk-dotnet/commit/54f99bfeee68185621bec0dc765f1c0faa00ba76))
* **offline:** keep a pull retryable when paging fails for a transient reason ([#801](https://github.com/honua-io/honua-sdk-dotnet/issues/801)) ([6fa4242](https://github.com/honua-io/honua-sdk-dotnet/commit/6fa4242295dd0cbf8f0dc9835db1cab60e4549d3))
* **offline:** keep an add queued when the client did not send it ([#824](https://github.com/honua-io/honua-sdk-dotnet/issues/824)) ([de1daba](https://github.com/honua-io/honua-sdk-dotnet/commit/de1daba312a18e6b368b6853d401bb0a21f67c80))
* **offline:** keep an add queued whenever the client proves it was not sent ([#801](https://github.com/honua-io/honua-sdk-dotnet/issues/801), [#802](https://github.com/honua-io/honua-sdk-dotnet/issues/802), [#804](https://github.com/honua-io/honua-sdk-dotnet/issues/804)) ([621bef5](https://github.com/honua-io/honua-sdk-dotnet/commit/621bef52faa72122866774f777b064924e05ba6a))
* **offline:** keep the conflict of a canceled add and report every changed value ([#833](https://github.com/honua-io/honua-sdk-dotnet/issues/833), [#824](https://github.com/honua-io/honua-sdk-dotnet/issues/824)) ([b9c4ecc](https://github.com/honua-io/honua-sdk-dotnet/commit/b9c4ecc95355a701697a3d2dd98748b830bd367e))
* **offline:** never add a row twice or overwrite a newer server value, and prove it live ([b365bdb](https://github.com/honua-io/honua-sdk-dotnet/commit/b365bdb5715f7890e5bf6dab28f2707b31d7d545))
* **offline:** release a claim once and count attempts of unexpected errors ([#950](https://github.com/honua-io/honua-sdk-dotnet/issues/950)) ([0e7702f](https://github.com/honua-io/honua-sdk-dotnet/commit/0e7702f7ca13c3dad25e28e3807395e049f57b48))
* **offline:** release every claim and keep the error that ended a push ([#785](https://github.com/honua-io/honua-sdk-dotnet/issues/785)) ([fee9293](https://github.com/honua-io/honua-sdk-dotnet/commit/fee92939513902a7604c31ab64e9ae2f1abf5be0))
* **offline:** send a key with every REST edit so a lost reply never adds a row twice ([#824](https://github.com/honua-io/honua-sdk-dotnet/issues/824)) ([11dbe23](https://github.com/honua-io/honua-sdk-dotnet/commit/11dbe2302c55acbf989afd977cfefab0669cf430))
* **offline:** send every edit when others get no answer or a client throws ([#950](https://github.com/honua-io/honua-sdk-dotnet/issues/950)) ([2b38349](https://github.com/honua-io/honua-sdk-dotnet/commit/2b38349d822935aaf60a38f8c75ca5a4b5682742))
* **offline:** settle refused edits and name the last answer ([#950](https://github.com/honua-io/honua-sdk-dotnet/issues/950)) ([81ae1a7](https://github.com/honua-io/honua-sdk-dotnet/commit/81ae1a72d3e04daabe457d6aa618d13fd7da4bd1))
* **offline:** stop a pull whose source repeats a page and proves nothing ([#800](https://github.com/honua-io/honua-sdk-dotnet/issues/800)) ([eddc94c](https://github.com/honua-io/honua-sdk-dotnet/commit/eddc94c02b18c55d4cc5ed4f80ba37177f9b1222))
* **offline:** trust the client's own reason only without a response ([#824](https://github.com/honua-io/honua-sdk-dotnet/issues/824)) ([e495e91](https://github.com/honua-io/honua-sdk-dotnet/commit/e495e9195872bc65c73bf685cc3cb2651ec7cf90))
* **ogc-features:** keep the results of a canceled batch of edits ([#804](https://github.com/honua-io/honua-sdk-dotnet/issues/804)) ([fae82ae](https://github.com/honua-io/honua-sdk-dotnet/commit/fae82aeedebfe6e481d75bc117b7e070ed1a943d))
* **ogc-features:** remove bool out parameter in TryBeginDispose (F3) ([5eb51b6](https://github.com/honua-io/honua-sdk-dotnet/commit/5eb51b65489376a719b4eb5eda052175815c75d8))
* **ogc-features:** replace a nested value on update like every other protocol ([#805](https://github.com/honua-io/honua-sdk-dotnet/issues/805)) ([9f4878b](https://github.com/honua-io/honua-sdk-dotnet/commit/9f4878bdc15e115fbee15062a659e360f9f853d4))
* **ogc-features:** report an unrelated error as itself when the caller also cancels ([#804](https://github.com/honua-io/honua-sdk-dotnet/issues/804)) ([a897e7a](https://github.com/honua-io/honua-sdk-dotnet/commit/a897e7a2f261388c7edb974c98c7f290d3acaed6))
* page by link header, count replica pages per read and honour the offset ([#806](https://github.com/honua-io/honua-sdk-dotnet/issues/806)) ([b36eb36](https://github.com/honua-io/honua-sdk-dotnet/commit/b36eb36685d2fafdb136f369ab57ed14d4999e6f))
* page GeoServices REST layers whose object IDs are text ([71e555a](https://github.com/honua-io/honua-sdk-dotnet/commit/71e555a1607d0c9290e7222b4c04ac871dc5231f)), closes [#872](https://github.com/honua-io/honua-sdk-dotnet/issues/872)
* **platform:** redact proposal capability, guard poll timeout/stream/paging overflow, fix NaN duplicate and encoded replay bypass ([40d30e3](https://github.com/honua-io/honua-sdk-dotnet/commit/40d30e32d716d83da9f8c97f97359848b08d54fa))
* **platform:** redact proposal capability, guard poll/stream/paging overflow, fix NaN duplicate and encoded replay bypass ([088f458](https://github.com/honua-io/honua-sdk-dotnet/commit/088f458d535291b7011c14540997ca5bddabd7d2))
* process selections on inline and artifact layers, WFS in north-first systems ([5dcd452](https://github.com/honua-io/honua-sdk-dotnet/commit/5dcd4526c8ad2965a9a6cd2afb45c52daba427f0)), closes [#871](https://github.com/honua-io/honua-sdk-dotnet/issues/871)
* **processes:** allow zero SearchRadius for unbounded near searches ([1cfcd7c](https://github.com/honua-io/honua-sdk-dotnet/commit/1cfcd7cb00a4a8514efdd7baa8fd9abe685a2c3c))
* **protocols:** harden WFS/OData/STA/EDR/GeoServices/gRPC parsing, headers, and disposal ([9add00d](https://github.com/honua-io/honua-sdk-dotnet/commit/9add00d1ce79769916cef89ef03f5cfd04a935e4))
* **protocols:** harden WFS/OData/STA/EDR/GeoServices/gRPC parsing, headers, and disposal ([0e39c74](https://github.com/honua-io/honua-sdk-dotnet/commit/0e39c74f9ca67ddd78300a4a5ada99223e355d6f))
* publish and enforce defaults and allowed values, and refuse circular plans ([#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([174096b](https://github.com/honua-io/honua-sdk-dotnet/commit/174096bf90ffed49253554461ad835e65964fe8c))
* raise every REST and gRPC failure as a HonuaException ([#773](https://github.com/honua-io/honua-sdk-dotnet/issues/773)) ([bf5026c](https://github.com/honua-io/honua-sdk-dotnet/commit/bf5026c51540fdcbf9cdfe21bdd37557fa95a214))
* raise lost pages, refused options and unreadable answers ([3dc771c](https://github.com/honua-io/honua-sdk-dotnet/commit/3dc771c97588490ef6a42930146acc5b73849881)), closes [#893](https://github.com/honua-io/honua-sdk-dotnet/issues/893)
* raise messages sent instead of images, and small client defects ([#900](https://github.com/honua-io/honua-sdk-dotnet/issues/900), [#913](https://github.com/honua-io/honua-sdk-dotnet/issues/913)) ([253c200](https://github.com/honua-io/honua-sdk-dotnet/commit/253c200b1658f613dd8c46baa77f6fbb624358f7))
* read a GML shell and ring that stand alone ([#912](https://github.com/honua-io/honua-sdk-dotnet/issues/912)) ([97f5761](https://github.com/honua-io/honua-sdk-dotnet/commit/97f57615e7bdb9983f1e0a56eca6ca34df1737e2))
* read a long event line in time proportional to its length ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([842e9ae](https://github.com/honua-io/honua-sdk-dotnet/commit/842e9ae7ca6aed276cb2e96d773f0ab61c20be05))
* read a long id list in parts and explain a filter that is too long for an address ([#828](https://github.com/honua-io/honua-sdk-dotnet/issues/828)) ([354b1fc](https://github.com/honua-io/honua-sdk-dotnet/commit/354b1fc394ca335e463c0fcb7821c483df0fe463))
* read an OData entity with fields named like an error as an entity ([#863](https://github.com/honua-io/honua-sdk-dotnet/issues/863)) ([463ff3c](https://github.com/honua-io/honua-sdk-dotnet/commit/463ff3cc45bd449b567f5eba9604dbe2ca0caf54))
* read downloaded replica changes in both reply forms ([#955](https://github.com/honua-io/honua-sdk-dotnet/issues/955)) ([6171f27](https://github.com/honua-io/honua-sdk-dotnet/commit/6171f273a4430c741512a67ec8c6d4ba5363792e))
* read every member, curve and surface of a GML or FlatGeobuf geometry ([#912](https://github.com/honua-io/honua-sdk-dotnet/issues/912), [#809](https://github.com/honua-io/honua-sdk-dotnet/issues/809)) ([0475830](https://github.com/honua-io/honua-sdk-dotnet/commit/04758302508565f7f81cfd09b0728dddf2a8df96))
* read every page of a list through one page walker ([#806](https://github.com/honua-io/honua-sdk-dotnet/issues/806)) ([c429c6f](https://github.com/honua-io/honua-sdk-dotnet/commit/c429c6fcb2ff52aabb5627fb7af771b63f09999d))
* read every row over Arrow, gRPC and OData ([#825](https://github.com/honua-io/honua-sdk-dotnet/issues/825)) ([6d2e8d6](https://github.com/honua-io/honua-sdk-dotnet/commit/6d2e8d66bc302b744f8879eb27f3831a76c111e2))
* read forms, object IDs and version jobs as they are ([db935bc](https://github.com/honua-io/honua-sdk-dotnet/commit/db935bcaca334c6da4403bd11c0903d5b0e44e71)), closes [#886](https://github.com/honua-io/honua-sdk-dotnet/issues/886)
* read GeoParquet times of day and INT96 timestamps, refuse a compound CRS without a vertical part ([47a17c5](https://github.com/honua-io/honua-sdk-dotnet/commit/47a17c5eba470ef0042128e345f699e9a9fc66f3)), closes [#864](https://github.com/honua-io/honua-sdk-dotnet/issues/864)
* read GML positions in every notation and bound the nesting of geometries ([#912](https://github.com/honua-io/honua-sdk-dotnet/issues/912), [#897](https://github.com/honua-io/honua-sdk-dotnet/issues/897)) ([9ed2c2e](https://github.com/honua-io/honua-sdk-dotnet/commit/9ed2c2e4b5d73fc7e778b0f4af9d6dc34e0e69a4))
* read null values of a GeoParquet column inside a group ([#831](https://github.com/honua-io/honua-sdk-dotnet/issues/831)) ([94323d0](https://github.com/honua-io/honua-sdk-dotnet/commit/94323d05834ac24bd5d91330c6fffae6a8aba7d1))
* read object ids, delta pages and WFS answers without losing or crashing on data ([#882](https://github.com/honua-io/honua-sdk-dotnet/issues/882)) ([3970406](https://github.com/honua-io/honua-sdk-dotnet/commit/39704067488da23715364c08f872d37bfd2ca172))
* read the byte order of a Zarr codec next to its use ([#899](https://github.com/honua-io/honua-sdk-dotnet/issues/899)) ([79cf9d6](https://github.com/honua-io/honua-sdk-dotnet/commit/79cf9d6b7db6e600cbeb2ccd79329a1ca670d0f1))
* read the document type of a streamed answer from its own type field ([#829](https://github.com/honua-io/honua-sdk-dotnet/issues/829)) ([a25985e](https://github.com/honua-io/honua-sdk-dotnet/commit/a25985e35354b082d6308e3669be21e9dcbafc65))
* read the object ID field from the server before naming an update by it ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877)) ([9f8569a](https://github.com/honua-io/honua-sdk-dotnet/commit/9f8569a23e9f570d90d19d58dcfbce5f5b820071))
* read the stored feature of an update only up to the size limit ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([e77b545](https://github.com/honua-io/honua-sdk-dotnet/commit/e77b545279fc3e76b891747a327363277a928c43))
* refuse a filter that compares a time of day with other text ([#864](https://github.com/honua-io/honua-sdk-dotnet/issues/864)) ([d510380](https://github.com/honua-io/honua-sdk-dotnet/commit/d51038039abe63b4088d4955ccb8eaf2e60241a3))
* refuse a GeoParquet payload limit that is not positive ([#874](https://github.com/honua-io/honua-sdk-dotnet/issues/874)) ([c9f4a5f](https://github.com/honua-io/honua-sdk-dotnet/commit/c9f4a5f965cad82f39fe660c541c0d243406317a))
* refuse a negative offset or limit and explain an order that cannot be applied ([#831](https://github.com/honua-io/honua-sdk-dotnet/issues/831)) ([6c5f5c8](https://github.com/honua-io/honua-sdk-dotnet/commit/6c5f5c8703a2043886ce82c5a88dc41ea7b3d5b3))
* refuse a northing-first read when the server names an unknown system ([#827](https://github.com/honua-io/honua-sdk-dotnet/issues/827)) ([8bd9105](https://github.com/honua-io/honua-sdk-dotnet/commit/8bd9105de40ef364ee301ef47190158d444e6fc6))
* refuse a TotalTimeout longer than 49 days when it is set ([#843](https://github.com/honua-io/honua-sdk-dotnet/issues/843)) ([1c53f0e](https://github.com/honua-io/honua-sdk-dotnet/commit/1c53f0ea3fee086ae0d49b3ee143133c228379d2))
* refuse an unusable saved form submission with the field that is wrong ([#845](https://github.com/honua-io/honua-sdk-dotnet/issues/845)) ([670f0f5](https://github.com/honua-io/honua-sdk-dotnet/commit/670f0f5e7b3e2e1db7f1f2746fa3309b80b5c1ca))
* refuse damaged format files and send names that the server reads ([#938](https://github.com/honua-io/honua-sdk-dotnet/issues/938)) ([2d94590](https://github.com/honua-io/honua-sdk-dotnet/commit/2d94590bcb72c0de1f2a0156b95cc3fc23aa5cac))
* refuse empty scene resolutions and unsafe package paths, accept extents across 180 degrees ([#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([575398b](https://github.com/honua-io/honua-sdk-dotnet/commit/575398b98fc1d92d5947268870a7b0049c97c992))
* refuse metre buffers in degrees in the geofence monitor and state the distance unit ([#878](https://github.com/honua-io/honua-sdk-dotnet/issues/878)) ([449baf1](https://github.com/honua-io/honua-sdk-dotnet/commit/449baf14a17c3759152947b7e1b48623d3e5dcf1))
* refuse to open a source whose address does not say which server it is on ([#861](https://github.com/honua-io/honua-sdk-dotnet/issues/861)) ([907d9b4](https://github.com/honua-io/honua-sdk-dotnet/commit/907d9b46289fd09748ac0af8058354fd59c3a2aa))
* refuse unknown GML elements that hold positions, and read orientable geometries ([#912](https://github.com/honua-io/honua-sdk-dotnet/issues/912)) ([ad0c680](https://github.com/honua-io/honua-sdk-dotnet/commit/ad0c6804f245ee48c6358a62f5130b5dddf17cc4))
* report a sign-in that gets no answer as a sign-in failure that wrote nothing ([#866](https://github.com/honua-io/honua-sdk-dotnet/issues/866)) ([cc74367](https://github.com/honua-io/honua-sdk-dotnet/commit/cc743674acc40af8993e28c49bede4f8210b8683))
* report extents, grids, short files and errors of the readers as they are ([#913](https://github.com/honua-io/honua-sdk-dotnet/issues/913), [#809](https://github.com/honua-io/honua-sdk-dotnet/issues/809)) ([ea41f93](https://github.com/honua-io/honua-sdk-dotnet/commit/ea41f93f9fff28fd72c861023080dbe880c8f088))
* report no possible commit when an HTTP error refuses a gRPC write ([#823](https://github.com/honua-io/honua-sdk-dotnet/issues/823)) ([c8591b4](https://github.com/honua-io/honua-sdk-dotnet/commit/c8591b4672e48111f27d5bd5e8c9480c61775812))
* report only the capabilities the server declares for a layer ([f6f498a](https://github.com/honua-io/honua-sdk-dotnet/commit/f6f498a2cdac107c5719b7aa867fbf421e9a8976)), closes [#889](https://github.com/honua-io/honua-sdk-dotnet/issues/889)
* report shortened recent errors, and no lowered limit on a failed bridged call ([#820](https://github.com/honua-io/honua-sdk-dotnet/issues/820)) ([0c074ac](https://github.com/honua-io/honua-sdk-dotnet/commit/0c074ac01ee8e94513d535261aea3c3ade8640a5))
* report that a keyed REST edit may be stored when an earlier attempt lost its reply ([#882](https://github.com/honua-io/honua-sdk-dotnet/issues/882)) ([44693af](https://github.com/honua-io/honua-sdk-dotnet/commit/44693aff161f48cd8ee5eee007986de6af414934))
* report that an aborted gRPC edit without a key may have committed ([#865](https://github.com/honua-io/honua-sdk-dotnet/issues/865)) ([250be5d](https://github.com/honua-io/honua-sdk-dotnet/commit/250be5dfb48a0167a40e0a10617b8628a0a80e42))
* resolve the code scanning findings of the geometry readers ([#912](https://github.com/honua-io/honua-sdk-dotnet/issues/912), [#922](https://github.com/honua-io/honua-sdk-dotnet/issues/922)) ([fd3d5fe](https://github.com/honua-io/honua-sdk-dotnet/commit/fd3d5feeddb3951fb2a0ead8a50154e53df7723e))
* return attributes from GeoJSON FeatureServer queries ([1e3507b](https://github.com/honua-io/honua-sdk-dotnet/commit/1e3507b62ba80d84ae01bff159917e62a4a4846e)), closes [#886](https://github.com/honua-io/honua-sdk-dotnet/issues/886)
* say that an OData write may have committed when its answer is unreadable ([#767](https://github.com/honua-io/honua-sdk-dotnet/issues/767)) ([39e503f](https://github.com/honua-io/honua-sdk-dotnet/commit/39e503f30623b06baec2e66459e688589fa1cc52))
* **scenes,geofencing,geometry:** port remaining bounded-read, channel-capacity, and GeoParquet 2.0 fixes ([#1000](https://github.com/honua-io/honua-sdk-dotnet/issues/1000)) ([#998](https://github.com/honua-io/honua-sdk-dotnet/issues/998)) ([4f42403](https://github.com/honua-io/honua-sdk-dotnet/commit/4f424030e291b91c09c8cdca8831c121b0840a9c))
* **scenes:** name the callback when it reports a cancellation ([#932](https://github.com/honua-io/honua-sdk-dotnet/issues/932)) ([cbb1d4b](https://github.com/honua-io/honua-sdk-dotnet/commit/cbb1d4ba366d3899aa4599be0f1e0624ce7212ce))
* **sdk:** batch 5 adversarial audit fixes (streaming, admin, AI, STAC, scenes, COG) ([e9e6688](https://github.com/honua-io/honua-sdk-dotnet/commit/e9e6688af2c89142f037ab2761fc7ea1e40b67ee))
* **sdk:** batch 5 adversarial audit fixes across streaming, admin, AI, STAC, scenes, and COG ([8dbab0c](https://github.com/honua-io/honua-sdk-dotnet/commit/8dbab0c7dd05ad9df128f97e2bd34d96a677a671))
* **sdk:** batch 6 adversarial audit fixes (processes, arrow, geocoding, field, cli) ([3c6bfc9](https://github.com/honua-io/honua-sdk-dotnet/commit/3c6bfc9c487970fa67ad063d71e65352727298e7))
* **sdk:** batch 6 adversarial audit fixes across processes, arrow, geocoding, field, and cli ([64f7258](https://github.com/honua-io/honua-sdk-dotnet/commit/64f7258857d34d3d587adb55213a91d97758a570))
* **sdk:** harden GeoServices rings/null ordinates, stream cursor keys, and portal token reads ([0d43546](https://github.com/honua-io/honua-sdk-dotnet/commit/0d435468f1cb24f461b1352d50d8d8eb8aa0b752))
* **sdk:** harden GeoServices rings/null ordinates, stream cursor keys, and portal token reads ([bb8dcc3](https://github.com/honua-io/honua-sdk-dotnet/commit/bb8dcc320b5138ec4a949cd7b2c488a7901c261f))
* **sdk:** harden offline journal/delete, OAuth expiry, envelope disposal, and binary vector parsers ([81a5d16](https://github.com/honua-io/honua-sdk-dotnet/commit/81a5d16c7ee6ca2263e54f0a0c9bef70a97e9c6c))
* **sdk:** harden offline journal/delete, OAuth expiry, envelope disposal, and binary vector parsers ([84f6506](https://github.com/honua-io/honua-sdk-dotnet/commit/84f6506a17e96a9101c0cb43212dca8691e2a7c7))
* **sdk:** harden parsers and codecs against fuzz-discovered edge cases ([7d1f4f2](https://github.com/honua-io/honua-sdk-dotnet/commit/7d1f4f295dd78ac1075519311dff5f74c60598c5))
* **sdk:** harden parsers and codecs against fuzz-discovered edge cases ([de4af62](https://github.com/honua-io/honua-sdk-dotnet/commit/de4af6202585f39c45102ce213390ce7c62d16f1))
* search extents past 180 degrees, type nested GML text, refuse pages sent as vector tiles ([#913](https://github.com/honua-io/honua-sdk-dotnet/issues/913), [#900](https://github.com/honua-io/honua-sdk-dotnet/issues/900)) ([43e491b](https://github.com/honua-io/honua-sdk-dotnet/commit/43e491bd91a86f0afa10dca64e73847ca523874f))
* select no rows for an empty id list ([#826](https://github.com/honua-io/honua-sdk-dotnet/issues/826)) ([adcac52](https://github.com/honua-io/honua-sdk-dotnet/commit/adcac522044559e6aa9a144eca59242ef6631233))
* select nothing for an empty ID list in Records, STAC and process calls ([#858](https://github.com/honua-io/honua-sdk-dotnet/issues/858)) ([cfe975e](https://github.com/honua-io/honua-sdk-dotnet/commit/cfe975e24dc7b9aa3106c689d3f6a3ab074e5c84))
* send an edit of a missing feature to review only when it had a known version ([#896](https://github.com/honua-io/honua-sdk-dotnet/issues/896)) ([0d5f5ba](https://github.com/honua-io/honua-sdk-dotnet/commit/0d5f5babed37544d88f5e92584c3ebe198684281))
* send an update named by its OBJECTID attribute with that ObjectId ([#877](https://github.com/honua-io/honua-sdk-dotnet/issues/877)) ([3482dbe](https://github.com/honua-io/honua-sdk-dotnet/commit/3482dbe51e9463d2b4c4489e62408696864d5a83))
* send catalogue, geocoding, STAC and records requests over one REST transport ([#771](https://github.com/honua-io/honua-sdk-dotnet/issues/771)) ([34d92b5](https://github.com/honua-io/honua-sdk-dotnet/commit/34d92b5903d4e44a83d9a3ce5d555c6ec8df408d))
* send coordinate systems of every authority and keep rows apart when filters are combined ([#906](https://github.com/honua-io/honua-sdk-dotnet/issues/906), [#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907), [#908](https://github.com/honua-io/honua-sdk-dotnet/issues/908)) ([b41a0cc](https://github.com/honua-io/honua-sdk-dotnet/commit/b41a0cc29413e02c958e4182fa6a29f979e5342c))
* send edits and queries to their branch version ([acd9943](https://github.com/honua-io/honua-sdk-dotnet/commit/acd9943e87902dee31bfd1aa4c7f8665b1d47239)), closes [#884](https://github.com/honua-io/honua-sdk-dotnet/issues/884)
* send geoprocessing requests the server accepts, in the declared coordinate system ([#908](https://github.com/honua-io/honua-sdk-dotnet/issues/908), [#906](https://github.com/honua-io/honua-sdk-dotnet/issues/906), [#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([8f4cfa1](https://github.com/honua-io/honua-sdk-dotnet/commit/8f4cfa17484ff3b3cb2e638b562ef26b171cab5f))
* send gRPC deletes that name only global ids ([c06d404](https://github.com/honua-io/honua-sdk-dotnet/commit/c06d404eeb482780d88c4925423152665dcb873c))
* send ids and versions as given and resume streams at the last read event ([#948](https://github.com/honua-io/honua-sdk-dotnet/issues/948)) ([6ec9203](https://github.com/honua-io/honua-sdk-dotnet/commit/6ec92033ac9a49da6b352ecae1dd1587267b9d5c))
* send JSON attributes over gRPC and keep decimal precision in MobileRequestConverters ([#879](https://github.com/honua-io/honua-sdk-dotnet/issues/879)) ([2c58150](https://github.com/honua-io/honua-sdk-dotnet/commit/2c581500f79e552043a989d9d7acb85de9911e2d))
* send process, spec, scene, coverage and WFS requests over the REST transport ([#772](https://github.com/honua-io/honua-sdk-dotnet/issues/772)) ([030ef02](https://github.com/honua-io/honua-sdk-dotnet/commit/030ef025a8cde8eaa90e7d257bd4eb50d17505ad))
* send the sort order of a STAC POST search as fields with directions ([a7274cb](https://github.com/honua-io/honua-sdk-dotnet/commit/a7274cb4811c635eca30bae505e0c2d7e591b7fa)), closes [#892](https://github.com/honua-io/honua-sdk-dotnet/issues/892)
* show an approver every argument of a call with secret values masked ([#819](https://github.com/honua-io/honua-sdk-dotnet/issues/819)) ([23d715c](https://github.com/honua-io/honua-sdk-dotnet/commit/23d715c28197461a09939a8b76e116d4eaf0a9f8))
* **skills:** regenerate llms.txt and extract AgentSkillsSnippetTests helpers ([fa8aa4e](https://github.com/honua-io/honua-sdk-dotnet/commit/fa8aa4ed4e81d1ba6715027749dcc2e1a5b482c0))
* start a stream after the sequence number or token that was stored ([e9046ff](https://github.com/honua-io/honua-sdk-dotnet/commit/e9046fffb367e77f625a480db394e595ff7b90a5)), closes [#891](https://github.com/honua-io/honua-sdk-dotnet/issues/891) [#893](https://github.com/honua-io/honua-sdk-dotnet/issues/893)
* stream the operations timeline when only release history is incomplete ([#918](https://github.com/honua-io/honua-sdk-dotnet/issues/918)) ([856c30b](https://github.com/honua-io/honua-sdk-dotnet/commit/856c30baeb3368f6ff4b1656ad569b9cf814d9c3))
* **streaming:** allow 6 default reconnect attempts and honor Clock in backoff delay ([5ab38a7](https://github.com/honua-io/honua-sdk-dotnet/commit/5ab38a7316d8208fb0809fae8119b781a4084fa7))
* **streaming:** allow 6 default reconnect attempts and honor Clock in backoff delay ([e0af37c](https://github.com/honua-io/honua-sdk-dotnet/commit/e0af37c2cd915d0f2744410896f6628ffc643aa2))
* **streaming:** dispose unpublished session when AttachSubscriptionsAsync throws during dispose ([b88a9fb](https://github.com/honua-io/honua-sdk-dotnet/commit/b88a9fbe5a82061cacba7eb2adf0577403672e33))
* the SRID of a geometry wins over the fallback CRS ([#909](https://github.com/honua-io/honua-sdk-dotnet/issues/909)) ([88fe0f7](https://github.com/honua-io/honua-sdk-dotnet/commit/88fe0f70cc577aa58e36a84e20bd4329f84a2baa))
* the test of a saved connection can still report a commit, because the server stores its result ([#844](https://github.com/honua-io/honua-sdk-dotnet/issues/844)) ([88ecab6](https://github.com/honua-io/honua-sdk-dotnet/commit/88ecab66813b18b46bc75b6ad6113493c34ff7bc))
* treat a missing answer like an empty one in form rules ([b473391](https://github.com/honua-io/honua-sdk-dotnet/commit/b47339129735eb9b6fada270c062ff8f9badd85f)), closes [#885](https://github.com/honua-io/honua-sdk-dotnet/issues/885)
* use a new scene token even when the snapshot callback throws ([#907](https://github.com/honua-io/honua-sdk-dotnet/issues/907)) ([e3207c8](https://github.com/honua-io/honua-sdk-dotnet/commit/e3207c8cf89ef6ed3b29763860eced26aec37a56))
* **wfs:** return the object ID of each updated feature ([#814](https://github.com/honua-io/honua-sdk-dotnet/issues/814)) ([699e605](https://github.com/honua-io/honua-sdk-dotnet/commit/699e605ece8d8d7552084e9f169a8af935822e39))
* zonal statistics honour an empty selection of zones and refuse any other ([#871](https://github.com/honua-io/honua-sdk-dotnet/issues/871)) ([53f6cb1](https://github.com/honua-io/honua-sdk-dotnet/commit/53f6cb195dfa1ef2b1bc39935a6a7eaa194f1dc2))
* zonal statistics refuse an empty selection of zones ([#871](https://github.com/honua-io/honua-sdk-dotnet/issues/871)) ([3d28c93](https://github.com/honua-io/honua-sdk-dotnet/commit/3d28c93b78e23602423629678f8c6345b1ca46a1))


### Documentation

* **admin:** replace inheritdoc with one-line summary for clean-code C1 ([68d3397](https://github.com/honua-io/honua-sdk-dotnet/commit/68d339739b7b9b15cceae6986c5325d840cffdf7))
* **admin:** say which jobs the operations timeline can miss ([673ac83](https://github.com/honua-io/honua-sdk-dotnet/commit/673ac83bcb422abdfa91f53b8356726b91da8374)), closes [#918](https://github.com/honua-io/honua-sdk-dotnet/issues/918)
* **ai:** answer the example's requests with their own id ([86ff687](https://github.com/honua-io/honua-sdk-dotnet/commit/86ff687f1716b4b5401d2931a26ffb4b6d43ced4)), closes [#916](https://github.com/honua-io/honua-sdk-dotnet/issues/916)
* compile all C# snippets in CI and align 7.0.0 compatibility docs ([#880](https://github.com/honua-io/honua-sdk-dotnet/issues/880)) ([340a613](https://github.com/honua-io/honua-sdk-dotnet/commit/340a613c467e87b3a709bd3bf03944e758df051b))
* describe large answers to writes and shapefile column names ([b87a4af](https://github.com/honua-io/honua-sdk-dotnet/commit/b87a4afb94bd0c1a598ad1934dfecc1e0878bfdf)), closes [#916](https://github.com/honua-io/honua-sdk-dotnet/issues/916)
* describe the size limit of the feature clients in one line ([#841](https://github.com/honua-io/honua-sdk-dotnet/issues/841)) ([3055359](https://github.com/honua-io/honua-sdk-dotnet/commit/305535956a3e665fac06baa9d27bce57568b955e))
* fix broken C# snippets and align 7.0.0 compatibility and migration docs ([#880](https://github.com/honua-io/honua-sdk-dotnet/issues/880)) ([b418830](https://github.com/honua-io/honua-sdk-dotnet/commit/b418830a7e7842e9c5cbbde73b7d2123aaa21202))
* generate docs/llms.txt coding-agent index with CI drift gate (NET-036) ([a7904e7](https://github.com/honua-io/honua-sdk-dotnet/commit/a7904e7d850fb00f15b9f1c829a78010cbf3c90b))
* give the changed public members one-line summaries ([50271a9](https://github.com/honua-io/honua-sdk-dotnet/commit/50271a983dfe283898e519eec0fa2c677cbdc922)), closes [#917](https://github.com/honua-io/honua-sdk-dotnet/issues/917)
* say what the error of a refused scene session shows ([#873](https://github.com/honua-io/honua-sdk-dotnet/issues/873)) ([f629f6a](https://github.com/honua-io/honua-sdk-dotnet/commit/f629f6ab60046f7a3292d2437a5941f99d1b16ce))
* say what the server check returns and how gRPC batches fail ([#757](https://github.com/honua-io/honua-sdk-dotnet/issues/757), [#833](https://github.com/honua-io/honua-sdk-dotnet/issues/833)) ([0692583](https://github.com/honua-io/honua-sdk-dotnet/commit/0692583c91b4faafd30ab33b510b6777491d2419))
* say which addresses a gRPC source may have ([#830](https://github.com/honua-io/honua-sdk-dotnet/issues/830)) ([aaf24ca](https://github.com/honua-io/honua-sdk-dotnet/commit/aaf24cabb9fdee9dfd64f6c5ddf1b44c08c40d06))
* say which servers batch geocoding works with ([e366743](https://github.com/honua-io/honua-sdk-dotnet/commit/e366743feb77fc407ddc5b336bdc235c3998e5c1)), closes [#901](https://github.com/honua-io/honua-sdk-dotnet/issues/901)
* **skills:** add complementary .NET SDK agent skills and AOT verification harness ([ddeb90c](https://github.com/honua-io/honua-sdk-dotnet/commit/ddeb90c4a52122b580f34bcb19517dcb1cb7617d))
* **skills:** add complementary .NET SDK agent skills and AOT verification harness ([b829112](https://github.com/honua-io/honua-sdk-dotnet/commit/b8291125c2c130d4b278ed5c436fc9bac0c5a677))
* **skills:** add draft starter skills and AOT-checked snippet test ([d7ec0b1](https://github.com/honua-io/honua-sdk-dotnet/commit/d7ec0b1036f7d16560d027385085202b104626f2))
* **skills:** add draft starter skills and AOT-checked snippet test ([15d2712](https://github.com/honua-io/honua-sdk-dotnet/commit/15d2712e5b8c8f34c0721194e5d5d43a928b2694))
* state how a native WFS request names a north-first CRS ([#871](https://github.com/honua-io/honua-sdk-dotnet/issues/871)) ([b606a6a](https://github.com/honua-io/honua-sdk-dotnet/commit/b606a6a963fc505a60071d318ba8b4cce9979b56))
* state how the GeoParquet payload limit bounds a page ([#874](https://github.com/honua-io/honua-sdk-dotnet/issues/874)) ([4220d92](https://github.com/honua-io/honua-sdk-dotnet/commit/4220d92f7ddde214189ede48c0a028759feb43cc))
* state net11.0 requirement up front across package READMEs (NET-109) ([698f6da](https://github.com/honua-io/honua-sdk-dotnet/commit/698f6dae26cbfb26e54c71a32f7cc042fe0830d5))
* state the CRS that a WFS box needs and what an inline layer refuses ([#871](https://github.com/honua-io/honua-sdk-dotnet/issues/871)) ([b46e1ba](https://github.com/honua-io/honua-sdk-dotnet/commit/b46e1ba8d5cf3f96e01eead7f5bc0bb14cb8e476))
* state the current minimum of live protocol tests ([fe3d3f8](https://github.com/honua-io/honua-sdk-dotnet/commit/fe3d3f866de0a36b63b9985c10c62114502a8bb7))
* state the unit of a geofence distance in one line ([#878](https://github.com/honua-io/honua-sdk-dotnet/issues/878)) ([5dfeb09](https://github.com/honua-io/honua-sdk-dotnet/commit/5dfeb09d2ee954126c8b417a60180f639ba1edf6))
* update JS gRPC-Web example to @honua/sdk and remove vendor term ([961334b](https://github.com/honua-io/honua-sdk-dotnet/commit/961334b9e4a7c795f61321b12f16eb591614c2a4))
* update JS gRPC-Web example to @honua/sdk and remove vendor term ([2241fe7](https://github.com/honua-io/honua-sdk-dotnet/commit/2241fe794123ba7daf8d63be4c214f58301eee95))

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

// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

// Request limits run on this clock when it is registered. An application's own TimeProvider does not change them.
internal sealed record RequestClock(TimeProvider Time);

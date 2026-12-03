# NativeAotSmoke

Minimal NativeAOT console sample exercising core Honua .NET SDK clients, DI registration, and
source-generated JSON serialization under `<PublishAot>true</PublishAot>` with zero trim or AOT
warnings.

## Publish and Run

```bash
dotnet publish examples/NativeAotSmoke/NativeAotSmoke.csproj \
  --configuration Release \
  --runtime linux-x64 \
  /p:PublishAot=true \
  /p:TreatWarningsAsErrors=true \
  --output artifacts/native-aot

./artifacts/native-aot/NativeAotSmoke
```

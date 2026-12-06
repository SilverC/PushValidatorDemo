# PushValidatorDemo
Push Validator Demo Application

## Build and test

CI restores and builds the complete solution, then runs five application smoke
tests under the archived Microsoft .NET Core 2.1 SDK image pinned in
`.github/workflows/dotnet.yml`. This preserves the application's existing target
framework and dependencies while making changes executable in CI.

The tests boot the real MVC application with a temporary SQLite identity database
and test-only configuration. They verify login-page rendering, anonymous access
protection, antiforgery enforcement, failed login behavior, and registration,
logout, and password login. The build/test container has no network access after
restore, and the tests do not require Duo or PushValidator credentials.

With the .NET Core 2.1 SDK and its OS dependencies available locally:

```sh
dotnet restore PushValidatorDemo.sln
dotnet build PushValidatorDemo.sln --configuration Release --no-restore
dotnet test tests/PushValidatorDemo.Tests/PushValidatorDemo.Tests.csproj --configuration Release --no-build --no-restore
```

The workflow's Docker commands provide the same environment on a current Linux
host. Test reports are retained as the `application-test-results` workflow artifact.

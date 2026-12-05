# Contributing to HSB

Thank you for helping. Bug reports, documentation fixes and code are all welcome.

* For anything larger than a small fix, open an issue first, so the work is not wasted.
* Run `dotnet test Tests/HSB.Tests` before sending a pull request, and add a test for what you fix or add.
* The developer documentation is generated: edit `docs-src/`, then run `dotnet run --project Tools/DocsBuilder`.
* A change of the public API shows up in `Tests/HSB.Tests/PublicApi.txt`: update it only when the change is intended.
* New source files start with the same license header as the others.

## License of contributions

By sending a contribution you state that you have the right to do so, and you license it under the
[Mozilla Public License 2.0](./LICENSE.md), the license of the project. The name and the logo of HSB are not part of it:
see [the readme](./Readme.md#license-name-and-logo).

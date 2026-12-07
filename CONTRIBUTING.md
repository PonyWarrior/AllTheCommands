# Contributing

Anyone can propose changes. You don't need any permissions on this repository.

## Pull request step by step

1. **Fork** the repository (the *Fork* button on GitHub).
2. Clone your fork and create a branch for your change, e.g. `git switch -c my-change`.
3. Clone [LECE](https://github.com/LocalExile/LocalExile-ClientExtender) next to this repository (`..\LocalExile-ClientExtender`). See the [README](README.md#requirements) for details.
4. Build and run the tests:

   ```powershell
   dotnet build AllTheCommands.slnx -c Release
   dotnet test AllTheCommands.slnx -c Release --no-build
   ```

5. Push the branch to your fork and open a **pull request to `main`**.

## What happens to your PR

- CI (the `build` workflow) builds the project and runs the tests automatically. A PR can only be merged once this check passes.
- The repository owner reviews the changes and decides whether to merge.
- One change per PR and a short "what and why" description make reviewing much easier.

## License

By submitting a PR, you agree that your contribution is licensed under [MIT](LICENSE), like the rest of the project.

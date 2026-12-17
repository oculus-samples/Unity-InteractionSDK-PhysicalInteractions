# Contributing to Interaction SDK Physical Interactions

## Development process

This project is maintained in Meta's internal repository and released to GitHub.
Use GitHub for public issues and pull requests.

## Pull requests

1. Fork the repository and branch from `main`.
2. Open the project with the Unity Editor version in
   [`ProjectSettings/ProjectVersion.txt`](ProjectSettings/ProjectVersion.txt).
3. Follow the surrounding code style and update the documentation if you change
   a public API or workflow.
4. Open the `ComprehensivePhysicalInteractions` sample scene using the steps in
   the [README](README.md#try-the-sample-scene) and verify the behavior you
   changed. For headset behavior, build and run the scene on a supported headset.
5. In the pull request, describe the change, how to reproduce it, and what you
   verified. Include any new or changed Unity `.meta` files, but not generated
   files or builds.

The internal automated test suite isn't included in this repository.

## Contributor License Agreement (CLA)

To accept your pull request, we need you to complete the
[Meta CLA](https://code.facebook.com/cla). You only need to do this once to
contribute to Meta's open source projects.

## Issues

For public bug reports, include your Unity and package versions, steps to
reproduce, and what you expected to happen. Report security issues through
[Meta's bug bounty program](https://bugbounty.meta.com/), not as public issues.

## License

By contributing, you agree that your contributions will be licensed under the
[LICENSE](LICENSE) file at the root of this repository.

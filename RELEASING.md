# Releasing

1. Update `CHANGELOG.md` with a `## [X.Y.Z] — date` section (the workflow extracts it; missing section fails the release).
2. Bump `<Version>` in `src/SitefinityCommunity.Mcp/SitefinityCommunity.Mcp.csproj`, `"version"` in `npm/package.json`, and `Version` in `src/SitefinityCommunity.Mcp.SitefinityPlugin/McpServicePlugin.cs` to the same X.Y.Z (CI fails on a mismatch, and the plugin constant is what the version handshake reports).
3. Commit, then tag and push:

       git tag vX.Y.Z
       git push origin master vX.Y.Z

   CI builds the self-contained binaries (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64) and creates the
   GitHub release with the CHANGELOG notes and tarballs attached.

4. Once the release is up, publish the npm shim manually (browser 2FA, no stored tokens):

       cd npm
       npm publish --access public

   Order matters: the npm package's postinstall downloads binaries from the vX.Y.Z release,
   so publish only after the release assets exist. The npm version must equal the tag.

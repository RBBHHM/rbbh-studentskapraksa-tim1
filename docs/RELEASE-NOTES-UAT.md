# Release notes — UAT smoke test and gateway diagnostics

Deploy both the new backend image on OCP and the matching IIS portal. The current portal has no legacy GitHub releases button and renders commit descriptions directly.

## Gateway route contract

The portal sends the following requests to its configured 3scale base URL. Verify that each method and path is mapped and forwarded to the backend with the existing authorization policy:

| Method | API path |
| --- | --- |
| GET | /api/release-notes/tracked |
| GET | /api/release-notes/tracked/{id} |
| GET | /api/release-notes/tracked/{environment}/{version} |
| PUT | /api/release-notes/tracked/{id} |

The external gateway path may also contain the service base path. Do not remove bearer authentication or RELEASE_NOTES_MANAGE to diagnose a failure.

## Save smoke test

1. Open a registered release as a user with RELEASE_NOTES_MANAGE.
2. Save a new comment, then refresh and reopen. Edit the comment again and verify the list preview and persisted text.
3. Verify a guest cannot edit and receives HTTP 403 if they attempt the API write.
4. Verify two separate administrators cannot silently overwrite each other's revision.
5. Check the backend logs for "Release comment update received" and "Release comment update saved". The deployment worker logs "Deployment release processed".
6. If the request fails, read the HTTP status in the portal and the existing IIS/Serilog transport warning ("RBI API request failed", Client=ReleaseNotes, Method=PUT), or "Release comment save failed". Browser developer tools may only show the Blazor SignalR connection because the request originates from IIS.
7. If HTTP 404 or 405 is returned and the backend has no request log, inspect the 3scale mapping rule, gateway policy and propagation. If the backend logs a database update failure, review its SQL error number and database grants with the DBA. HTTP 401/403 requires checking the token and authorization, 409 means the revision changed and must be refreshed, 500 requires backend diagnostics. The absence of an OCP log alone is not proof of a gateway problem.

Do not put comments, raw responses, credentials or tokens in logs. No database migration is needed for this change.

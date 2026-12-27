// Single entry point for the frontend tests.
//
// `node tests/frontend/run.ts` runs the registered `node:test` suites in this
// process, with no child-process fan-out: the test runner's default isolation
// spawns one process per file, which a restricted sandbox denies with EPERM.
// A plain `node --test "tests/frontend/*.test.ts"` does the same work on an
// unrestricted machine; this entry point is the portable form.
//
// Add new test files to the imports below.

import './format.test.ts';
import './login-hook.test.ts';
import './quota-layout.test.ts';
import './view.test.ts';
import './cleanup-view.test.ts';

const fs = require("node:fs");
const path = require("node:path");

// GraphQL Inspector's official --onComplete callback receives structured changes.
// Do not scrape colored CLI output or treat arbitrary tool errors as breaking changes.
module.exports = ({ breakingChanges }) => {
  if (breakingChanges.length === 0) return;

  const destination = "/reports/inspector-result.json";
  fs.mkdirSync(path.dirname(destination), { recursive: true });
  const result = breakingChanges
    .map(c => ({
      type: c.type,
      path: c.path ?? "",
      message: c.message,
      meta: c.meta ?? null,
    }))
    .sort((a, b) => a.path.localeCompare(b.path) || a.type.localeCompare(b.type));

  fs.writeFileSync(destination, JSON.stringify({ breakingChanges: result }, null, 2) + "\n");
};

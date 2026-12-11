const fs = require("node:fs");
const path = require("node:path");

module.exports = ({ breakingChanges }) => {
  const reportPath = "/reports/breaking-changes.json";
  if (breakingChanges.length === 0) {
    return;
  }

  fs.mkdirSync(path.dirname(reportPath), { recursive: true });
  const result = {
    breakingChanges: breakingChanges.map(c => ({
      type: c.type,
      path: c.path ?? null,
      message: c.message,
      criticality: c.criticality.level,
      reason: c.criticality.reason ?? null,
    })),
  };
  fs.writeFileSync(reportPath, JSON.stringify(result, null, 2) + "\n");
};

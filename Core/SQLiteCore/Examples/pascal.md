```pascal
program SQLitePascalExample;
type
  {$DATABASE TABLE=departments PRIMARYKEY=id}
  Department = record
    id: integer;
    name: string;
  end;
  {$DATABASE TABLE=employees PRIMARYKEY=id FOREIGNKEY=department_id REFERENCES=departments(id)}
  Employee = record
    id: integer;
    department_id: integer;
    name: string;
    salary: double;
  end;
var department: Department;
    employee: Employee;
    statement, status: Integer;
    employeeName: String;
begin
  if SqliteOpen('example.db') = 0 then
    Writeln('SQLite open failed: ', SqliteLastError())
  else
  begin
    statement := SqlitePrepare('INSERT OR REPLACE INTO departments(id, name) VALUES(?, ?)');
    SqliteBindInt(statement, 1, 1);
    SqliteBindText(statement, 2, 'Engineering');
    status := SqliteStep(statement);
    SqliteFinalize(statement);

    department.id := 1;
    department.name := 'Engineering';
    employee.id := 7;
    employee.department_id := department.id;
    employee.name := 'Ada';
    employee.salary := 125000.0;
    statement := SqlitePrepare('INSERT INTO employees(id, department_id, name, salary) VALUES(?, ?, ?, ?)');
    SqliteBindInt(statement, 1, employee.id);
    SqliteBindInt(statement, 2, employee.department_id);
    SqliteBindText(statement, 3, employee.name);
    SqliteBindDouble(statement, 4, employee.salary);
    status := SqliteStep(statement);
    SqliteFinalize(statement);

    statement := SqlitePrepare('SELECT name FROM employees WHERE id = ?');
    SqliteBindInt(statement, 1, employee.id);
    if SqliteStep(statement) = SQLITE_ROW then
    begin
      SqliteColumnText(statement, 0, employeeName, 1024);
      Writeln('Read: ', employeeName);
    end;
    SqliteFinalize(statement);

    statement := SqlitePrepare('UPDATE employees SET salary = ? WHERE id = ?');
    SqliteBindDouble(statement, 1, 130000.0);
    SqliteBindInt(statement, 2, employee.id);
    status := SqliteStep(statement);
    SqliteFinalize(statement);
    statement := SqlitePrepare('DELETE FROM employees WHERE id = ?');
    SqliteBindInt(statement, 1, employee.id);
    status := SqliteStep(statement);
    SqliteFinalize(statement);
    SqliteClose();
  end;
end.
```
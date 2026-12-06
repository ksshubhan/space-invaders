<?php
// Re-created during the rebuild: the registration script was not printed in the write-up
// (the code printed under "RegisterF.php" is a copy of checkAllTitlesOwnedF.php).
// Written to match what Web.cs sends: name, surname, username, the salted password hash
// (already hashed by PasswordManager.cs on the client) and the salt.
define('DB_SERVER', 'localhost');
define('DB_USERNAME', 'root');
define('DB_PASSWORD', '');
define('DB_NAME', 'spaceinvaders');

$conn = establishConnection(DB_SERVER, DB_USERNAME, DB_PASSWORD, DB_NAME);

$name     = isset($_POST['name']) ? trim($_POST['name']) : '';
$surname  = isset($_POST['surname']) ? trim($_POST['surname']) : '';
$username = isset($_POST['username']) ? trim($_POST['username']) : '';
$password = isset($_POST['password']) ? trim($_POST['password']) : '';
$salt     = isset($_POST['salt']) ? trim($_POST['salt']) : '';

if ($name === '' || $surname === '' || $username === '' || $password === '' || $salt === '')
{
    echo "Registration failed";
}
else if (doesUsernameExist($conn, $username))
{
    echo "Username already exists";
}
else
{
    // New players start with no points
    $stmt = $conn->prepare("INSERT INTO users (name, surname, username, password, points, salt) VALUES (?, ?, ?, ?, 0, ?)");
    $stmt->bind_param("sssss", $name, $surname, $username, $password, $salt);

    if ($stmt->execute())
    {
        echo "Registration successful";
    }
    else
    {
        echo "Registration failed";
    }

    $stmt->close();
}

closeConnection($conn);

// Function to establish a database connection
function establishConnection($server, $username, $password, $dbname)
{
    $conn = new mysqli($server, $username, $password, $dbname);

    // Check for connection errors
    if ($conn->connect_error) {
        die("Connection failed: " . $conn->connect_error);
    }

    return $conn;
}

// Function to check if a username exists in the database
function doesUsernameExist($conn, $usernameToCheck)
{
    $stmt = $conn->prepare("SELECT id FROM users WHERE username = ?");
    $stmt->bind_param("s", $usernameToCheck);
    $stmt->execute();
    $result = $stmt->get_result();
    $exists = $result->num_rows > 0;
    $stmt->close();

    return $exists;
}

// Function to close the database connection
function closeConnection($conn)
{
    $conn->close();
}
?>

<?php
// Re-created during the rebuild: this script is called by Web.cs but was not printed in the
// write-up. It returns the salt stored for a username as plain text (empty if there is no
// such user), so that the client can hash the entered password with the same salt.
define('DB_SERVER', 'localhost');
define('DB_USERNAME', 'root');
define('DB_PASSWORD', '');
define('DB_NAME', 'spaceinvaders');

$conn = new mysqli(DB_SERVER, DB_USERNAME, DB_PASSWORD, DB_NAME);

// Check for connection errors
if ($conn->connect_error) {
    die("Connection failed: " . $conn->connect_error);
}

$username = isset($_POST['username']) ? $_POST['username'] : '';

$stmt = $conn->prepare("SELECT salt FROM users WHERE username = ?");
$stmt->bind_param("s", $username);
$stmt->execute();
$result = $stmt->get_result();

if ($result->num_rows > 0)
{
    $row = $result->fetch_assoc();
    echo trim($row['salt']);
}

$stmt->close();
$conn->close();
?>
